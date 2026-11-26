# BCore

`BCore` is a small, integer-only, portable B-like language implementation targeting `net10.0` and `ILanguageCore`.

It provides lexing, parsing, an explicit AST, C emission, completion words, highlighting, and a manual. It is not historical B compatibility.

## Smoke test

```powershell
dotnet build .\BCore\BCore.csproj -c Release
```

A host can call `BLanguageCore.GenerateC("auto x; x = 41; print(x + 1);")` and compile the generated C with the shared Console runtime.
