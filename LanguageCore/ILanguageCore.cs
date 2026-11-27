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
    IReadOnlyList<string> SupportedRuntimeCoreIds => Id switch
    {
        "c" => ["math", "console", "graphics", "sqlite", "file", "arguments", "csv", "json", "datetime", "crypto", "integers", "floating-point", "booleans", "strings", "regex", "random"],
        "basic" => ["math", "console", "graphics", "file", "arguments", "json", "datetime", "crypto", "integers", "floating-point", "booleans", "strings", "random"],
        "pascal" => ["math", "console", "file", "arguments", "json", "datetime", "crypto", "integers", "floating-point", "booleans", "strings", "random"],
        "fortran77-bounded" or "compact-forth-79" or "portable-b" or "small-bcpl-block" or "cobol" or "javascript-procedural-c11" or "tcl-procedural-c11" or "algol60-bounded" or "sql-c11-bounded" => ["console"],
        "plm-bounded" or "modula-2-bounded" or "ratfor-c11" => ["math", "console", "arguments", "json", "datetime", "crypto", "integers", "floating-point", "booleans", "strings", "regex", "random"],
        "lisp-bounded" or "lua-procedural-bounded" or "rexx-procedural-bounded" => ["console"],
        "awk-bounded" => ["console", "file", "arguments", "json", "datetime", "crypto"],
        _ => []
    };
    string GetManualMarkdown();
    string GenerateC(string source);
}
