# BcplCore

`BcplCore` is a small classic block-language implementation targeting `net10.0` and `ILanguageCore`.

It includes modular lexing, syntax, parsing, C emission, highlighting/completions, and a manual. It is not full BCPL compatibility.

## Smoke test

```powershell
dotnet build .\BcplCore\BcplCore.csproj -c Release
```

A host can call `BcplLanguageCore.GenerateC("LET X = 40; LET Y = X + 2; PRINT Y")` and compile the generated C with the shared Console runtime.
