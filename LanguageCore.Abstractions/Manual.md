# LanguageCore.Abstractions Manual

This library defines the reusable contract for a language front end used by KatjeCompiler and other .NET applications.

## `ILanguageCore`

| Member | Contract |
|---|---|
| `Id` | Stable, nonlocalized identifier for the language. |
| `Name` | Display name of the language. |
| `SourceExtensions` | File extensions accepted by this implementation. |
| `CompletionWords` | Language vocabulary available to editor completion. |
| `HighlightingRules` | Regular-expression rules mapping source tokens to `SyntaxTokenCategory` values. |
| `GetManualMarkdown()` | Returns the reference documentation describing this implementation's supported syntax. |
| `GenerateC(string source)` | Parses/translates or passes through source and returns C source, or throws a source-positioned `LanguageSyntaxException`. |

## Shared diagnostics and tokens

`SyntaxTokenCategory` distinguishes keywords, types, functions, strings, numbers, comments, and preprocessor text. `SyntaxHighlightingRule` pairs a pattern with a category. `LanguageDiagnostic` records a message, one-based source line and column, and severity. `LanguageSyntaxException` carries the diagnostic so the IDE can report translation errors consistently.

## Implementing a language core

Create a separate library that references this project. Implement every `ILanguageCore` member, make the returned manual precise about supported syntax, and report unsupported constructs rather than silently dropping them. Keep editor UI and compiler invocation outside the language library. If the language translates to C, document runtime-core requirements so the application can compose matching C helpers before building.
