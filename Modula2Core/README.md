# Modula-2 bounded language core

`Modula2Core` is an independent .NET 10 class library implementing `ILanguageCore` for an explicitly bounded Modula-2 subset. It recognizes `.mod` files, exposes completion and syntax-highlighting metadata, embeds its manual, reports unsupported or invalid source using `LanguageSyntaxException` diagnostics with line/column locations, and emits C11.

## Build and sample

```powershell
dotnet build Modula2Core\Modula2Core.csproj -c Release
```

`Samples\Hello.mod` demonstrates modules/imports, constants, subranges, records, zero-based arrays, enumerations, procedures, structured control flow, InOut/RealInOut, and MathLib0. `Samples\Hello.c` is the generated C output.
Compile and run it with MSVC:

```powershell
cl /nologo /std:c11 /W4 /WX Modula2Core\Samples\Hello.c
.\Hello.exe
```

A host obtains C by constructing `Modula2LanguageCore` and calling `GenerateC(source)`. Argument/date-time intrinsics and the bounded JSON/Crypto operations described in `Manual.md` call the existing shared `rb_*` runtime APIs. `Samples\RuntimeIntrinsics.mod` with `Samples\sample.json` demonstrates the mapping. `Samples\RuntimeIntrinsics.c` compiles warning-clean as an object; link it with the shared runtime to execute it. Only used helper prototypes and headers are emitted.
The `.mod` frontend is registered in KatjeCompiler and `FacePage.slnx`. `Samples\Hello.mod` reads from stdin and writes through the shared console runtime.

See `Manual.md` for the supported grammar and deliberate limits, including array and subrange bounds behavior.
