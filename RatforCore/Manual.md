# RATFOR C11 subset manual

RatforCore translates a bounded RATFOR/C-style source subset to portable C11. The core is independent of the IDE and implements `ILanguageCore`; it accepts `.rat` and `.r` files and returns generated C source.

## Statements

- C-style declarations, assignments, calls, and expression statements terminated with `;` (a newline may terminate a simple statement).
- Braced blocks: `{ ... }`.
- `if (condition) statement [else statement]`, `while (condition) statement`, and `for (initializer; condition; step) statement`.
- `do statement while (condition);`.
- `switch (expression) { case constant: statements; ... default: statements; }`.
- `break`, `next` (translated to C `continue`), `continue`, and `return`.
- `define NAME replacement` or `define(NAME, replacement)` produces a C preprocessor definition. Function-like macros are intentionally unsupported.

Traditional relational/logical operators are lowered to C: `.lt.`, `.le.`, `.eq.`, `.ne.`, `.ge.`, `.gt.`, `.and.`, `.or.`, `.not.`, `.true.`, and `.false.`. Standard C operators are also accepted. Operators are case-insensitive in the dotted form.

The translator wraps source statements in `int main(void)`, emits only the standard headers needed by the source, and relies on C11's implicit successful status when `main` reaches the end. A bare `return` exits with status zero; `return expression;` returns an integer-compatible expression. Include declarations and function definitions are outside this bounded subset; use ordinary C declarations inside the generated main body. `break`/`next` placement is left to the C compiler to validate.

## Shared runtime builtins

The translator maps these direct source names to the shared runtime APIs and emits only the required declarations/includes: `rb_console_write_text`, `rb_console_write_integer`, `rb_console_newline`, and `rb_console_read_number`; `ARG_COUNT()` and `ARG(index)`; `JSON_READ_FILE`, `JSON_WRITE_FILE`, `JSON_GET_STRING`, `JSON_GET_NUMBER`, `JSON_GET_BOOLEAN`, `JSON_ENCODE_STRING`, `JSON_WRITE_STRING_FILE`; `DATETIME_NOW`, `DATETIME_FORMAT`, `DATETIME_PARSE_ISO8601`; and `CRYPTO_BASE64_ENCODE`, `CRYPTO_BASE64_DECODE`, `CRYPTO_HEX_ENCODE`, `CRYPTO_HEX_DECODE`, `CRYPTO_SHA1`, `CRYPTO_SHA224`, `CRYPTO_SHA256`, `CRYPTO_CRC32`. Pass the exact arguments documented by the corresponding `rb_*` C signatures. Programs using these builtins must be linked with the shared runtime that implements those APIs.

## Sample

`Samples/hello.rat` demonstrates a macro, stdin numeric input, shared-runtime console output, a loop, conditional `next`, and a switch. `Samples/hello.c` is its generated C sample. From this directory:

```powershell
dotnet run --project .\RatforCore.csproj
```

The project itself is a library; call `new RatforLanguageCore().GenerateC(source)` from a host or test harness to translate source. Compile generated code with a C11 compiler, for example `cl /nologo /std:c11 /W4 /WX /TC generated.c` (with the usual MSVC C-runtime deprecation define if required by the toolchain).
