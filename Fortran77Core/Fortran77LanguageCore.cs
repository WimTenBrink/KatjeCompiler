namespace Fortran77Core;

public sealed class Fortran77LanguageCore : ILanguageCore
{
    private static readonly string[] Words = [
        "PROGRAM", "END", "INTEGER", "REAL", "DOUBLE", "PRECISION", "PRINT", "IF", "THEN", "END IF",
        "+", "-", "*", "/", "=", "/=", "<", "<=", ">", ">=", ".EQ.", ".NE.", ".LT.", ".LE.", ".GT.", ".GE."
    ];
    private static readonly SyntaxHighlightingRule[] Rules = [
        new(@"^.{6}(?:\s*)(?:PROGRAM|END|INTEGER|REAL|DOUBLE|PRECISION|PRINT|IF|THEN)\b", SyntaxTokenCategory.Keyword),
        new(@"^.{6}(?:\s*)(?:INTEGER|REAL|DOUBLE\s+PRECISION)\b", SyntaxTokenCategory.Type),
        new(@"[A-Za-z_][A-Za-z0-9_]*\s*(?=\()", SyntaxTokenCategory.Function),
        new(@"\b\d+(?:\.\d*)?(?:[EeDd][+-]?\d+)?|\.\d+(?:[EeDd][+-]?\d+)?", SyntaxTokenCategory.Number),
        new(@"^[Cc*!].*$|!.*$", SyntaxTokenCategory.Comment)
    ];

    public string Id => "fortran77-bounded";
    public string Name => "Fortran 77 (bounded fixed-form subset)";
    public IReadOnlyList<string> SourceExtensions => [".f77", ".f"];
    public IReadOnlyList<string> CompletionWords => Words;
    public IReadOnlyList<SyntaxHighlightingRule> HighlightingRules => Rules;

    public string GenerateC(string source)
    {
        IReadOnlyList<IReadOnlyList<FortranToken>> tokens = FortranLexer.Lex(source);
        FortranProgram program = FortranParser.Parse(tokens);
        return FortranCGenerator.Generate(program);
    }

    public string GetManualMarkdown()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Fortran77Core.Manual.md")
            ?? throw new InvalidOperationException("The Fortran 77 manual resource is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
