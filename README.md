# KatjeCompiler

KatjeCompiler is a Windows MDI IDE with compiler, language, and runtime core libraries. Its standalone solution is `KatjeCompiler.slnx`.

The IDE supports BASIC, C, Pascal, Fortran 77, ALGOL 60, Forth, B, BCPL, AWK, Lisp, COBOL, SQL, PL/M, Modula-2, RATFOR, JavaScript, Lua, Rexx, and Tcl. The compiler provides separate language and runtime core assemblies, per-project runtime selection, and selective C generation, including system information, disk searches, TCP/UDP networking, and serial communication for BASIC, C, and Pascal. See [KatjeCompiler documentation](KatjeCompiler/README.md), the [user manual](KatjeCompiler/Manual.md), and the [runtime API matrix](Core/RuntimeCore/README.md).

## Repository layout

This solution is self-contained with respect to the KatjeShared solution. Browser, logging, WinForms, AI-provider, and document code is compiled into the `KatjeCompiler` application project; no sibling KatjeShared checkout is required. Projects declare their directly used NuGet packages, with versions centralized in `Directory.Packages.props`; NuGet package restore is still required.

Build from this checkout with:

```powershell
dotnet build .\KatjeCompiler.slnx --configuration Release
```

