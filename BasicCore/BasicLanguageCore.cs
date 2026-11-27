namespace KatjeCompiler.Core;

public sealed class BasicLanguageCore : ILanguageCore
{
    private static readonly string[] Words = [
        "LET", "DIM", "PRINT", "IF", "THEN", "ELSE", "GOTO", "GOSUB", "RETURN", "FOR", "TO", "STEP", "NEXT", "WHILE", "WEND", "DATA", "READ", "RESTORE", "PAUSE", "END", "STOP", "CLS", "INK", "PAPER", "COLOR", "LOCATE", "SCREEN", "INPUT", "OPEN", "CLOSE", "REM", "ABS", "INT", "SGN", "SQR", "SQRT", "SIN", "COS", "TAN", "ATN", "ASIN", "ACOS", "LOG", "LOG10", "LN", "EXP", "POWER", "POW", "FLOOR", "CEIL", "ROUND", "TRUNC", "RND", "RANDOMSEED", "RANDOMUINT32", "RANDOMRANGE", "RANDOMREAL", "UTF8VALID", "PARSEDOUBLE", "FORMATDOUBLE$", "BOOLEAN$", "FORMATINT64$", "FORMATUINT64$", "LEN", "LEFT$", "RIGHT$", "MID$", "CHR$", "ASC", "STR$", "VAL"
    ];

    private static readonly SyntaxHighlightingRule[] Rules = [
        new(@"\b(LET|DIM|PRINT|IF|THEN|ELSE|GOTO|GOSUB|RETURN|FOR|TO|STEP|NEXT|WHILE|WEND|DATA|READ|RESTORE|PAUSE|END|STOP|CLS|INK|PAPER|COLOR|LOCATE|SCREEN|INPUT|OPEN|CLOSE|REM)\b", SyntaxTokenCategory.Keyword),
        new(@"\b(ABS|INT|SGN|SQR|SQRT|SIN|COS|TAN|ATN|ASIN|ACOS|LOG|LOG10|LN|EXP|POWER|POW|FLOOR|CEIL|ROUND|TRUNC|RND|RANDOMSEED|RANDOMUINT32|RANDOMRANGE|RANDOMREAL|UTF8VALID|LEN|LEFT\$|RIGHT\$|MID\$|CHR\$|ASC|STR\$|VAL)\b", SyntaxTokenCategory.Function),
        new("\"(?:\"\"|[^\"])*\"", SyntaxTokenCategory.String),
        new(@"\b\d+(\.\d+)?\b", SyntaxTokenCategory.Number),
        new(@"(?i)\bREM\b.*$|'[^\r\n]*", SyntaxTokenCategory.Comment)
    ];

    public string Id => "basic";
    public string Name => "BASIC";
    public IReadOnlyList<string> SourceExtensions => [".bas"];
    public IReadOnlyList<string> CompletionWords => Words;
    public IReadOnlyList<SyntaxHighlightingRule> HighlightingRules => Rules;

    public string GenerateC(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        try
        {
            BasicProgram program = new Parser().Parse(source);
            return new SingleFileCEmitter().Emit(program);
        }
        catch (BasicSyntaxException exception)
        {
            throw new LanguageSyntaxException(new LanguageDiagnostic(exception.Message, exception.Line, exception.Column));
        }
        catch (BasicLexException exception)
        {
            throw new LanguageSyntaxException(new LanguageDiagnostic(exception.Message, exception.Line, exception.Column));
        }
    }

    public string GetManualMarkdown()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("KatjeCompiler.Core.BASIC_SPEC.md")
            ?? throw new InvalidOperationException("The KatjeCompiler language manual resource is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
