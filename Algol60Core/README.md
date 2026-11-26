# Algol60Core

`Algol60Core` is an independent, reusable `ILanguageCore` implementation translating a small structured ALGOL 60-inspired dialect to C11. It targets `net10.0` and depends only on `LanguageCore.Abstractions`.

## Implemented subset

- Source extension: `.alg`; case-insensitive keywords and identifiers. `%` begins a line comment.
- A program is enclosed by `BEGIN` and `END`, with an optional final period.
- Top-level `INTEGER` and `REAL` declarations with comma-separated variable names; declarations precede executable statements.
- Assignments use `:=`.
- `PRINT(expression)` and `OUT(expression)` output one numeric value.
- Arithmetic `+`, `-`, `*`, `/`, unary signs, and parentheses; relational `=`, `!=`, `<>`, `<`, `<=`, `>`, `>=` in simple IF conditions.
- `IF condition THEN statement [ELSE statement]`; nested `BEGIN ... END` statement blocks are supported. Semicolons separate statements and terminate declarations.
- Source-positioned diagnostics for malformed syntax, undeclared/duplicate names, and unsupported characters.

This is intentionally not full ALGOL 60. It omits procedure declarations/calls, labels and `GOTO`, `for`/`while`/`step`/`until` loops, arrays, own variables, call-by-name, strings, Boolean operators, input, and classic ALGOL I/O syntax. Declarations are allowed only at the outermost program level. `INTEGER` maps to C `int`; `REAL` maps to C `double`.

Translation constructs a restricted syntax tree and emits safe prefixed identifiers (`alg_`); raw source is never inserted into C. `PRINT` and `OUT` call the shared `rb_console_write_number` and `rb_console_newline` functions, so consuming build plans must include ConsoleCore. Arithmetic uses native C operators and this dialect has no math-function syntax, so no `rb_math_*` call is emitted.

## Use and smoke check

Use `new Algol60LanguageCore()` and call `GenerateC(source)`. `GetManualMarkdown()`, completion words, highlighting rules, `.alg` extension, and `ILanguageCore` identity are exposed for host applications.

A quick SDK-only smoke check (no test project or test-framework dependency) can be run from this directory:

```powershell
dotnet build .\Algol60Core.csproj -c Release
dotnet new console -o .\bin\SmokeCheck --framework net10.0
dotnet add .\bin\bin\SmokeCheck\SmokeCheck.csproj reference .\Algol60Core.csproj
```

Replace `bin\SmokeCheck\Program.cs` with:

```csharp
using Algol60Core;
using LanguageCore.Abstractions;

var core = new Algol60LanguageCore();
const string source = "BEGIN\nINTEGER count;\nREAL result;\ncount := 2 + 3;\nIF count > 4 THEN OUT(count) ELSE PRINT(result);\nEND.";
string c = core.GenerateC(source);
if (!c.Contains("alg_count = (2 + 3);", StringComparison.Ordinal) ||
    !c.Contains("rb_console_write_number", StringComparison.Ordinal) ||
    !core.SourceExtensions.Contains(".alg"))
    throw new InvalidOperationException("ALGOL translation smoke check failed.");
try { core.GenerateC("BEGIN\nINTEGER n;\nn := missing;\nEND"); throw new InvalidOperationException("Undeclared symbol was accepted."); }
catch (LanguageSyntaxException ex) when (ex.Diagnostic.Line == 3 && ex.Diagnostic.Column > 0) { }
Console.WriteLine(c);
```

Run `dotnet run --project .\bin\bin\SmokeCheck\SmokeCheck.csproj -c Release`. The generated C expects the ConsoleCore prelude when compiled as a complete program. Remove the `SmokeCheck` folder after the check if you do not need it.
