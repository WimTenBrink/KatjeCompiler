# PL/M bounded language core

`PlmCore` is an independent .NET 10 class library implementing `ILanguageCore` for a documented PL/M-inspired subset. It recognizes `.plm` files, exposes completion and syntax-highlighting metadata, provides an embedded manual, reports unsupported or invalid source with `LanguageSyntaxException` line/column diagnostics, and emits C11.

## Build and sample

```powershell
dotnet build PlmCore\PlmCore.csproj -c Release
```

`Samples\sum.plm` reads a count from standard input, initializes a fixed BYTE array, totals its contents using a range DO loop, and calls a procedure. `Samples\sum.generated.c` is its runtime-composed C output. Compile and run it with MSVC:

```powershell
cl /nologo /std:c11 /W4 /WX /Fe:PlmCore\Samples\sum.exe PlmCore\Samples\sum.generated.c
'5' | .\PlmCore\Samples\sum.exe
```

A host obtains C by constructing `PlmLanguageCore` and calling `GenerateC(source)`. Argument/date-time mappings and the bounded JSON/Crypto intrinsic set described in `Manual.md` map directly to the shared `rb_*` runtime. `Samples\RuntimeIntrinsics.plm` plus `Samples\sample.json` demonstrate their source syntax. The generated `Samples\RuntimeIntrinsics.c` compiles warning-clean as an object; link it with the shared runtime to execute it. C declarations and standard headers are emitted only for used helpers.
The language core is registered in KatjeCompiler and included in `FacePage.slnx`.

See `Manual.md` for grammar and limitations.
