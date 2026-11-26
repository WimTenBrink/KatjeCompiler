# LanguageCore.Abstractions

LanguageCore.Abstractions defines the platform-neutral contract shared by KatjeCompiler language front ends. `ILanguageCore` exposes a stable language ID and name, source extensions, code-completion vocabulary, syntax-highlighting rules, a Markdown manual, and a method to generate C from source.

The library also defines shared syntax-token categories and source diagnostics, including `LanguageSyntaxException`. It contains no WinForms controls or compiler process management. See [Manual.md](Manual.md) for the interface contract and implementation guidance.
