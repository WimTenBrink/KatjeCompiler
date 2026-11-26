# ALGOL 60 Core Manual

## Purpose

This core implements a bounded ALGOL 60-inspired structured language for simple numeric programs. It is a reusable `ILanguageCore` translator to C, not a standards-complete ALGOL 60 compiler.

## Example

```algol
BEGIN
    INTEGER count;
    REAL value;
    count := 2 + 3 * 4;
    value := count / 2.0;
    IF count > 10 THEN
        BEGIN
            OUT(count);
            PRINT(value)
        END
    ELSE
        PRINT(0);
END.
```

Files use `.alg`; keywords and names are case-insensitive. `%` begins a comment through end-of-line.

## Grammar summary

- One outer `BEGIN ... END` program; a period after the final END is optional.
- Zero or more outer declarations before statements: `INTEGER a, b;` or `REAL value;`.
- Assignments: `identifier := expression`.
- Numeric output: `PRINT(expression)` or `OUT(expression)`.
- `IF relational-expression THEN statement [ELSE statement]`.
- Nested compound statements use `BEGIN statement; ... END`; semicolons separate statements.
- Expressions contain declared variables, decimal/scientific numbers, unary `+`/`-`, parentheses, `+ - * /`, and one relation (`=`, `!=`, `<>`, `<`, `<=`, `>`, `>=`) for IF conditions.

`INTEGER` becomes C `int`, `REAL` becomes C `double`. All identifiers must be declared once at outer scope. PRINT and OUT each output a single number followed by a newline.

## Boundaries and generated C

Procedures, labels, `GOTO`, loops, arrays, `own`, call-by-name, Boolean operators, strings, input, and canonical ALGOL standard I/O are not implemented. Nested blocks may not contain declarations. The lexer/parser reject unsupported source instead of passing it through.

The translator emits only C syntax assembled from validated tokens and prefixes user identifiers with `alg_`; source text is never embedded verbatim. It uses C operators for arithmetic. PRINT and OUT call the shared `rb_console_write_number` and `rb_console_newline` functions from ConsoleCore; include that runtime in the consuming build. This subset has no math intrinsics and makes no `rb_math_*` calls. Errors are `LanguageSyntaxException` values with 1-based source line/column in `Diagnostic`.

## Host API and smoke check

`Algol60LanguageCore` implements `ILanguageCore` and provides `GenerateC`, `.alg` extension metadata, completion words, highlighting patterns, and embedded manual text via `GetManualMarkdown()`.

For a self-contained smoke test, build with `dotnet build .\Algol60Core.csproj -c Release`, then follow the SDK console harness in `README.md`. It translates the sample, checks identifier-mangled C and ConsoleCore calls, and verifies a line/column diagnostic for an undeclared name. It requires only the .NET 10 SDK; remove the harness folder afterward. Generated C can be compiled with a C11 compiler when paired with ConsoleCore.
