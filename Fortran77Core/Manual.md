# Fortran 77 Core Manual

## Purpose

This core accepts a small, explicit fixed-form Fortran 77 subset and emits C source. It is intended for simple learning examples and translation experiments, not compatibility with arbitrary historical Fortran.

## Source format

Files use `.f77` or `.f`. Every non-comment source line follows fixed-form columns: columns 1–5 are blank or a numeric statement label, column 6 is blank or `0`, and statement text begins in column 7 and ends by column 72. Continuation markers are rejected. `C`, `c`, or `*` in column 1 marks a full-line comment; `!` starts an inline comment. Keywords and identifiers are case-insensitive.

```fortran
      PROGRAM SAMPLE
      INTEGER COUNT
      REAL VALUE
      COUNT = 2 + 3 * 4
      VALUE = COUNT / 2.0
      IF (COUNT .GT. 10) THEN
      PRINT *, COUNT, VALUE
      END IF
      END PROGRAM SAMPLE
```

## Supported statements and expressions

- Program delimiters: `PROGRAM name` and `END` or `END PROGRAM [name]`.
- Declarations before executable statements: `INTEGER`, `REAL`, `DOUBLE PRECISION`, with comma-separated variable names.
- Assignment: `variable = expression`.
- List-directed numeric output: `PRINT *, expression [, expression ...]`.
- Structured IF: `IF (relational-condition) THEN`, body statements, and `END IF`; blocks can nest.
- Numeric expressions: variables, decimal/scientific literals (including `D` exponents), unary `+`/`-`, parentheses, and `+ - * /` with conventional precedence.
- IF comparisons: `=`, `/=`, `<`, `<=`, `>`, `>=`, or dotted forms `.EQ.`, `.NE.`, `.LT.`, `.LE.`, `.GT.`, `.GE.`.

`INTEGER` maps to C `int`; `REAL` and `DOUBLE PRECISION` map to C `double`. All variables must be declared exactly once. Numeric PRINT values are separated by a single space and followed by a newline.

## Boundaries

This dialect intentionally excludes implicit typing, arrays, labels/branches, continuation cards, FORMAT, strings, procedures, logical operators, single-line IF, arithmetic/computed IF, and input. Comparisons are for IF conditions only. It does not claim full Fortran 77 compatibility. Diagnostics use 1-based original source line and column positions.

C names are generated with an `f77_` prefix from parsed identifiers; arbitrary source text is never pasted into generated C. Arithmetic is emitted as native C operators. PRINT calls `rb_console_write_number`, `rb_console_write_text`, and `rb_console_newline`, supplied by the shared ConsoleCore; consuming build plans must include that runtime core. No `rb_math_*` calls are needed for the implemented operators.

## Host API

`Fortran77LanguageCore` implements `ILanguageCore`. Call `GenerateC(source)` to translate source. Malformed input throws `LanguageSyntaxException`, whose `Diagnostic` provides the message and 1-based line and column. The core also supplies `.f77`/`.f` extensions, completion words, highlighting patterns, and this manual through `GetManualMarkdown()`.

## Smoke procedure

Build with `dotnet build .\Fortran77Core.csproj -c Release`. For a dependency-free functional check, follow the SDK console smoke procedure in `README.md`: create a temporary `SmokeCheck` console app inside this project folder, reference this project, translate the included PROGRAM/INTEGER/IF/PRINT sample, verify generated `f77_` and `rb_console_*` calls, and verify an undeclared-name diagnostic reports line 2. The check requires only the .NET 10 SDK and can be removed afterward. To compile generated C as an executable, prepend/link the shared ConsoleCore implementation and use a C11 compiler.
