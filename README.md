# KatjeCompiler

KatjeCompiler contains BasicStudio, CompilerCore, and the language and runtime core implementations. Its standalone solution is `KatjeCompiler.slnx`.

BasicStudio is a Windows MDI IDE for BASIC, C, Pascal, Fortran 77, ALGOL 60, Forth, B, BCPL, AWK, Lisp, COBOL, SQL, PL/M, Modula-2, RATFOR, JavaScript, Lua, Rexx, and Tcl. The compiler provides separate language and runtime core assemblies, per-project runtime selection, and selective C generation. See [BasicStudio documentation](BasicStudio/README.md), the [user manual](BasicStudio/Manual.md), and the [runtime API matrix](Core/RuntimeCore/README.md).

## Repository layout

This repository is designed to be checked out beside the shared-library repository:

```text
C:\Projects\KatjeCompiler\
C:\Projects\KatjeShared\
```

Clone `https://gitrepos.org/katje/KatjeShared.git` to `C:\Projects\KatjeShared` before building. Compiler and language/runtime project references to shared libraries use that sibling checkout, so changes made there are the same source consumed by KatjeCompiler.

Build from this checkout with:

```powershell
dotnet build .\KatjeCompiler.slnx --configuration Release
```

