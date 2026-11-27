# KatjeCompiler

KatjeCompiler contains BasicStudio, CompilerCore, and the language and runtime core implementations. Its standalone solution is `KatjeCompiler.slnx`.

BasicStudio is a Windows MDI IDE for BASIC, C, Pascal, Fortran 77, ALGOL 60, Forth, B, BCPL, AWK, Lisp, COBOL, SQL, PL/M, Modula-2, RATFOR, JavaScript, Lua, Rexx, and Tcl. The compiler provides separate language and runtime core assemblies, per-project runtime selection, and selective C generation. See [BasicStudio documentation](BasicStudio/README.md), the [user manual](BasicStudio/Manual.md), and the [runtime API matrix](Core/RuntimeCore/README.md).

## Repository layout

This solution is self-contained with respect to the KatjeShared solution. The support projects used by KatjeCompiler live under `SharedLibraries/` and are built from this repository; no sibling KatjeShared checkout is required. NuGet package restore is still required.

Build from this checkout with:

```powershell
dotnet build .\KatjeCompiler.slnx --configuration Release
```

