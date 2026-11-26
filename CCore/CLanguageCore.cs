namespace CCore;

public sealed class CLanguageCore : ILanguageCore
{
    private static readonly string[] Words = [
        "auto", "break", "case", "char", "const", "continue", "default", "do", "double", "else", "enum", "extern", "float", "for", "goto", "if", "inline", "int", "long", "register", "restrict", "return", "short", "signed", "sizeof", "static", "struct", "switch", "typedef", "union", "unsigned", "void", "volatile", "while", "_Bool", "_Complex", "_Generic", "_Imaginary", "_Noreturn", "_Static_assert", "_Thread_local", "printf", "scanf", "puts", "malloc", "free", "sin", "cos", "tan", "asin", "acos", "atan", "atan2", "pow", "sqrt", "log", "log10", "exp", "fabs", "ceil", "floor", "round", "trunc", "fmod", "M_PI", "#include", "#define"
    ];
    private static readonly SyntaxHighlightingRule[] Rules = [
        new(@"\b(auto|break|case|char|const|continue|default|do|double|else|enum|extern|float|for|goto|if|inline|int|long|register|restrict|return|short|signed|sizeof|static|struct|switch|typedef|union|unsigned|void|volatile|while|_Bool|_Complex|_Generic|_Imaginary|_Noreturn|_Static_assert|_Thread_local)\b", SyntaxTokenCategory.Keyword),
        new(@"\b(sin|cos|tan|asin|acos|atan|atan2|pow|sqrt|log|log10|exp|fabs|ceil|floor|round|trunc|fmod|printf|scanf|puts|malloc|free)\b", SyntaxTokenCategory.Function),
        new(@"\b[0-9]+(\.[0-9]*)?([eE][+-]?[0-9]+)?\b", SyntaxTokenCategory.Number),
        new(@"""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*'", SyntaxTokenCategory.String),
        new(@"//.*|/\*[\s\S]*?\*/", SyntaxTokenCategory.Comment),
        new(@"^\s*#\s*\w+.*$", SyntaxTokenCategory.Preprocessor)
    ];

    public string Id => "c";
    public string Name => "C11";
    public IReadOnlyList<string> SourceExtensions => [".c"];
    public IReadOnlyList<string> CompletionWords => Words;
    public IReadOnlyList<SyntaxHighlightingRule> HighlightingRules => Rules;
    public string GenerateC(string source) => source ?? throw new ArgumentNullException(nameof(source));
    public string GetManualMarkdown() => ReadManual();

    private static string ReadManual()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("CCore.Manual.md")
            ?? throw new InvalidOperationException("The C language manual resource is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
