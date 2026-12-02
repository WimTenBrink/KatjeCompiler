# KatjeCompiler

KatjeCompiler is a Windows MDI IDE with compiler, language, and runtime core libraries. Its standalone solution is `KatjeCompiler.slnx`.

The IDE supports BASIC, C, Pascal, Fortran 77, ALGOL 60, Forth, B, BCPL, AWK, Lisp, COBOL, SQL, PL/M, Modula-2, RATFOR, JavaScript, Lua, Rexx, and Tcl. The compiler provides separate language and runtime core assemblies, per-project runtime selection, and selective C generation, including system information, disk searches, TCP/UDP networking, and serial communication for BASIC, C, and Pascal. See [KatjeCompiler documentation](KatjeCompiler/README.md), the [user manual](KatjeCompiler/Manual.md), and the [runtime API matrix](Core/RuntimeCore/README.md).

## Repository layout

This solution is self-contained with respect to the KatjeShared solution. Browser, logging, WinForms, AI-provider, and document code is compiled into the `KatjeCompiler` application project; no sibling KatjeShared checkout is required. Projects declare their directly used NuGet packages, with versions centralized in `Directory.Packages.props`; NuGet package restore is still required.

Build from this checkout with:

```powershell
dotnet build .\KatjeCompiler.slnx --configuration Release
```

## NuGet packages

All class-library projects in `KatjeCompiler.slnx` are packable NuGet packages named after their project; the WinForms IDE executable is excluded. Package versions and repository metadata are set centrally in `Directory.Build.props`. Project references are included as NuGet dependencies, so publish the complete library package set together.

The repository-level `NuGet.Config` includes the Katje feed at `https://nuget.katje.org/v3/index.json` and nuget.org. To create the packages without publishing them:

```powershell
dotnet pack .\KatjeCompiler.slnx --configuration Release --output .\artifacts\nuget -p:Version=1.0.0
```

To pack and publish the library packages, run the PowerShell command `& .\Publish-NuGet.ps1 -Version 1.0.0`. It reuses the Windows DPAPI-protected feed key at `%AppData%\Katje\NuGet\api-key.dpapi` (shared with the KatjeShared publisher); if no key exists, it prompts securely and stores it for the current Windows user. Use `-ResetApiKey` to replace the saved key, and use a new package version for each release.

