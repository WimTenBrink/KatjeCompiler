namespace LispCore;

public sealed class LispLanguageCore : ILanguageCore
{
    private static readonly string[] Words =
    [
        "setq", "progn", "if", "print", "not", "and", "or", "t", "nil",
        "+", "-", "*", "/", "mod", "=", "<", "<=", ">", ">="
    ];

    private static readonly SyntaxHighlightingRule[] Rules =
    [
        new(@"\b(setq|progn|if|print|not|and|or|t|nil)\b", SyntaxTokenCategory.Keyword),
        new(@"\b\d+\b", SyntaxTokenCategory.Number),
        new(@";.*$", SyntaxTokenCategory.Comment)
    ];

    public string Id => "lisp-integer-subset";
    public string Name => "Lisp (bounded integer subset)";
    public IReadOnlyList<string> SourceExtensions => [".lisp", ".lsp"];
    public IReadOnlyList<string> CompletionWords => Words;
    public IReadOnlyList<SyntaxHighlightingRule> HighlightingRules => Rules;

    public string GenerateC(string source)
    {
        IReadOnlyList<LispToken> tokens = LispLexer.Lex(source);
        IReadOnlyList<LispForm> forms = LispParser.Parse(tokens);
        return new LispCGenerator().Generate(forms);
    }

    public string GetManualMarkdown()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("LispCore.Manual.md")
            ?? throw new InvalidOperationException("The Lisp language manual resource is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
