# KatjeCompiler Core

`BasicCore` is the platform-independent .NET 10 implementation of the KatjeCompiler language front end, runtime, and `ILanguageCore` implementation. It contains tokenization, syntax/AST, recursive-descent parsing, the step-capable interpreter, an indexed 8-bit graphics surface, and the single-file C11 emitter/compiler driver. The shared `ILanguageCore` contract lives in `LanguageCore.Abstractions` and is also implemented by `CCore` and `PascalCore`.

The generated C is built with LLVM Clang. Its driver supports target triples and sysroots, discovers a standard LLVM installation, and can use Visual Studio's C compiler for Windows-native non-graphics programs. Clang cross-compilation requires a matching target SDK/toolchain; it does not bundle every platform's headers, linker, or runtime.

The library has no WinForms dependency so it can also be used from command-line or cross-platform tooling.
