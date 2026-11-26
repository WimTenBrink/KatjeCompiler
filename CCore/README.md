# CCore

CCore is the `ILanguageCore` implementation for direct C11 projects in KatjeCompiler. It identifies `.c` sources, provides C syntax highlighting rules, completion words and its embedded reference manual, and passes source text through as generated C for Clang compilation.

The user's C remains the program source; CCore does not translate or constrain it. Compiler diagnostics are reported by Clang. See [Manual.md](Manual.md) for the C11 editor/build reference.
