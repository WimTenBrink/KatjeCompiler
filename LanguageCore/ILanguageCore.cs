namespace LanguageCore;

public enum SyntaxTokenCategory
{
    Keyword,
    Type,
    Function,
    String,
    Number,
    Comment,
    Preprocessor
}

public sealed record SyntaxHighlightingRule(string Pattern, SyntaxTokenCategory Category);
public sealed record LanguageDiagnostic(string Message, int Line, int Column, string Severity = "Error");

public sealed class LanguageSyntaxException(LanguageDiagnostic diagnostic) : Exception($"{diagnostic.Message} at line {diagnostic.Line}, column {diagnostic.Column}.")
{
    public LanguageDiagnostic Diagnostic { get; } = diagnostic ?? throw new ArgumentNullException(nameof(diagnostic));
}

public interface ILanguageCore
{
    string Id { get; }
    string Name { get; }
    IReadOnlyList<string> SourceExtensions { get; }
    IReadOnlyList<string> CompletionWords { get; }
    IReadOnlyList<SyntaxHighlightingRule> HighlightingRules { get; }
    string GetManualMarkdown();
    string GenerateC(string source);
}
