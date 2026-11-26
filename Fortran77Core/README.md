# Fortran77Core

`Fortran77Core` is an independent, reusable `ILanguageCore` implementation that translates a deliberately bounded, fixed-form Fortran 77 teaching dialect to C11. It targets `net10.0` and depends only on `LanguageCore.Abstractions`.

## Implemented subset

- Source extensions: `.f77` and `.f`; case-insensitive keywords and identifiers.
- Fixed-form layout: columns 1–5 contain spaces or a numeric statement label; column 6 must be blank or `0`; source text is read from columns 7–72. Continuations are rejected. A line with `C`, `c`, or `*` in column 1 is a comment; `!` starts an inline comment.
- `PROGRAM name` and final `END` or `END PROGRAM`.
- `INTEGER`, `REAL`, and `DOUBLE PRECISION` declarations, before executable statements; comma-separated names.
- `name = expression` assignments and `PRINT *, expression [, expression ...]`.
- Arithmetic `+`, `-`, `*`, `/`, unary signs, and parentheses; relational operators `=`, `/=`, `<`, `<=`, `>`, `>=` and `.EQ.`, `.NE.`, `.LT.`, `.LE.`, `.GT.`, `.GE.` for IF conditions.
- Structured `IF (condition) THEN` / `END IF` blocks; blocks may nest.
- Useful diagnostics with original source line and column for invalid fixed-form columns, unsupported characters/syntax, missing declarations, duplicate declarations, and malformed blocks.

This is not a complete Fortran 77 compiler. Arrays, implicit typing, labels and `GOTO`, continuation cards, FORMAT descriptors, strings, functions/subroutines, logical operators, computed/arithmetic IF, I/O beyond list-directed numeric `PRINT *`, and legacy extensions are not implemented. Declarations must appear before executable statements. `REAL` and `DOUBLE PRECISION` both map to C `double`; `INTEGER` maps to C `int`. Integer arithmetic follows C integer semantics (including integer division).

Generated identifiers are prefixed (`f77_`) and source text is parsed into a restricted syntax tree: the translator never inserts arbitrary source text into C. `PRINT *` uses the shared `rb_console_write_number`, `rb_console_write_text`, and `rb_console_newline` functions, so the consuming build must include ConsoleCore. Arithmetic uses C operators; this subset has no math-function syntax and therefore emits no `rb_math_*` calls.

## Use and smoke check

Instantiate `new Fortran77LanguageCore()` and call `GenerateC(source)`. `GetManualMarkdown()`, `CompletionWords`, `HighlightingRules`, `SourceExtensions`, and `ILanguageCore` identity are available to host applications.

A quick SDK-only smoke check (no test project or test-framework dependency) can be run from this directory:

```powershell
dotnet build .\Fortran77Core.csproj -c Release
dotnet new console -o .\bin\SmokeCheck --framework net10.0
dotnet add .\bin\bin\SmokeCheck\SmokeCheck.csproj reference .\Fortran77Core.csproj
```

Replace `bin\SmokeCheck\Program.cs` with:

```csharp
using Fortran77Core;
using LanguageCore.Abstractions;

var core = new Fortran77LanguageCore();
const string source = "      PROGRAM DEMO\n      INTEGER I\n      I = 2 + 3\n      IF (I .GT. 4) THEN\n      PRINT *, I\n      END IF\n      END PROGRAM DEMO\n";
string c = core.GenerateC(source);
if (!c.Contains("f77_i = (2 + 3);", StringComparison.Ordinal) ||
    !c.Contains("rb_console_write_number", StringComparison.Ordinal) ||
    !core.SourceExtensions.Contains(".f77"))
    throw new InvalidOperationException("Fortran translation smoke check failed.");
try { core.GenerateC("      PROGRAM X\n      PRINT *, MISSING\n      END\n"); throw new InvalidOperationException("Undeclared symbol was accepted."); }
catch (LanguageSyntaxException ex) when (ex.Diagnostic.Line == 2 && ex.Diagnostic.Column > 0) { }
Console.WriteLine(c);
```

Run `dotnet run --project .\bin\bin\SmokeCheck\SmokeCheck.csproj -c Release`. The generated C expects the ConsoleCore prelude when compiled as a complete program. Remove the `SmokeCheck` folder after the check if you do not need it.
