namespace Algol60Core;

public sealed class Algol60LanguageCore : ILanguageCore
{
    private static readonly string[] Words = [
        "BEGIN", "END", "INTEGER", "REAL", "IF", "THEN", "ELSE", "PRINT", "OUT",
        ":=", "+", "-", "*", "/", "=", "!=", "<>", "<", "<=", ">", ">=", "(", ")", ";"
    ];
    private static readonly SyntaxHighlightingRule[] Rules = [
        new(@"\b(BEGIN|END|IF|THEN|ELSE)\b", SyntaxTokenCategory.Keyword),
        new(@"\b(INTEGER|REAL)\b", SyntaxTokenCategory.Type),
        new(@"\b(PRINT|OUT)\b", SyntaxTokenCategory.Function),
        new(@"\b\d+(?:\.\d*)?(?:[Ee][+-]?\d+)?|\.\d+(?:[Ee][+-]?\d+)?", SyntaxTokenCategory.Number),
        new(@"%.*$", SyntaxTokenCategory.Comment)
    ];

    public string Id => "algol60-bounded";
    public string Name => "ALGOL 60 (bounded structured subset)";
    public IReadOnlyList<string> SourceExtensions => [".alg"];
    public IReadOnlyList<string> CompletionWords => Words;
    public IReadOnlyList<SyntaxHighlightingRule> HighlightingRules => Rules;

    public string GenerateC(string source)
    {
        IReadOnlyList<AlgolToken> tokens = AlgolLexer.Lex(source);
        AlgolProgram program = AlgolParser.Parse(tokens);
        return AlgolCGenerator.Generate(program);
    }

    public string GetManualMarkdown()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Algol60Core.Manual.md")
            ?? throw new InvalidOperationException("The ALGOL 60 manual resource is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
