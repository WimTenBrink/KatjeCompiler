namespace AwkCore;

public sealed class AwkLanguageCore : ILanguageCore
{
    private static readonly string[] Words = ["BEGIN", "END", "print", "if", "else", "next", "$0"];
    private static readonly SyntaxHighlightingRule[] Rules =
    [
        new(@"\b(BEGIN|END|if|else|next|print)\b", SyntaxTokenCategory.Keyword),
        new(@"\b[0-9]+(\.[0-9]*)?([eE][+-]?[0-9]+)?\b", SyntaxTokenCategory.Number),
        new("\"(?:\\\\.|[^\"\\\\])*\"", SyntaxTokenCategory.String),
        new(@"#.*$", SyntaxTokenCategory.Comment)
    ];

    public string Id => "awk-bounded";
    public string Name => "AWK (record-processing subset)";
    public IReadOnlyList<string> SourceExtensions => [".awk"];
    public IReadOnlyList<string> CompletionWords => Words;
    public IReadOnlyList<SyntaxHighlightingRule> HighlightingRules => Rules;

    public string GenerateC(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        AwkProgram program = new AwkParser(new AwkLexer(source).Lex()).Parse();
        return new AwkCGenerator().Generate(program);
    }

    public string GetManualMarkdown()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AwkCore.Manual.md")
            ?? throw new InvalidOperationException("The AWK language manual resource is missing.");
        using StreamReader reader = new(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
