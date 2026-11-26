# ForthCore

`ForthCore` implements a compact, independently usable Forth-79-inspired language core for generated C output.

- Target: `net10.0`
- Interface: `LanguageCore.Abstractions.ILanguageCore`
- Core dialect: `CompactForth79`
- Source extensions: `.4th`, `.forth`

See `Manual.md` for the exact bounded subset.

## Smoke test

From `C:\Projects\FacePage`:

```powershell
dotnet build .\ForthCore\ForthCore.csproj -c Release
```

A self-contained test host can call `ForthLanguageCore.GenerateC("1 2 + . CR")` and verify that generated C contains `printf` and exits successfully.
