# AwkCore

AwkCore is the reusable KatjeCompiler language-core implementation for a documented, single-file AWK subset. It tokenizes and parses AWK rules, generates C for the existing Clang pipeline, exposes editor highlighting and completion words, and provides its manual as an embedded resource.

## Supported dialect

The current subset supports `BEGIN` and `END` blocks, record rules with numeric conditions, unconditional action blocks, `$0`, numeric variables and arithmetic, comparisons, logical operators, `print`, `if`/`else`, and `next`. Input records are read from standard input. It deliberately does not claim compatibility with POSIX awk or GNU awk; arrays, fields `$1` onward, regular expressions, functions, ranges, and the many standard built-ins are not implemented.

## Use

Reference `AwkCore.csproj` and use `AwkLanguageCore` through `ILanguageCore`. `GenerateC` returns standalone C source; unsupported constructs produce an explicit diagnostic rather than being silently ignored.
