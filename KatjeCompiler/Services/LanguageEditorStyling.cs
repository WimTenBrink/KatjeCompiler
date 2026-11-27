namespace KatjeCompiler.Services;

public static class LanguageEditorStyling
{
    private static readonly IReadOnlyDictionary<SyntaxTokenCategory, TextStyle> Styles = new Dictionary<SyntaxTokenCategory, TextStyle>
    {
        [SyntaxTokenCategory.Keyword] = new(Brushes.CornflowerBlue, null, FontStyle.Regular),
        [SyntaxTokenCategory.Type] = new(Brushes.LightSkyBlue, null, FontStyle.Regular),
        [SyntaxTokenCategory.Function] = new(Brushes.Khaki, null, FontStyle.Regular),
        [SyntaxTokenCategory.String] = new(Brushes.SandyBrown, null, FontStyle.Regular),
        [SyntaxTokenCategory.Number] = new(Brushes.LightGreen, null, FontStyle.Regular),
        [SyntaxTokenCategory.Comment] = new(Brushes.SeaGreen, null, FontStyle.Regular),
        [SyntaxTokenCategory.Preprocessor] = new(Brushes.MediumPurple, null, FontStyle.Regular)
    };

    public static void Apply(FastColoredTextBox editor, ILanguageCore languageCore, bool ignoreCase)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(languageCore);
        if (editor.IsDisposed) return;
        editor.Range.ClearStyle(StyleIndex.All);
        RegexOptions options = RegexOptions.Compiled | (ignoreCase ? RegexOptions.IgnoreCase : RegexOptions.None);
        foreach (SyntaxHighlightingRule rule in languageCore.HighlightingRules)
            editor.Range.SetStyle(Styles[rule.Category], new Regex(rule.Pattern, options));
    }
}
