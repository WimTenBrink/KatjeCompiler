# PL/M bounded subset manual

This independent core translates a documented PL/M-inspired subset to C11. Keywords and identifiers are case-insensitive. Source files use `.plm`; comments use `// ...` or `/* ... */`.

## Supported syntax

- File-scope `DECLARE` statements for BYTE, ADDRESS, INTEGER, and REAL scalars or fixed arrays: `DECLARE count INTEGER;` and `DECLARE data(16) BYTE;`. Array sizes are 1–1,000,000 and indexes are zero-based; generated C does not add dynamic bounds checks.
- Zero-argument procedures in `label: PROCEDURE; ... END label;` form. Procedures and the main program share the file-scope variables.
- One required main `DO; ... END;` block; nested `DO;`, `DO WHILE condition;`, and `DO variable = start TO limit [BY step];` loops.
- IF/THEN/ELSE/END, CALL, RETURN, assignments using `:=` or `=`, PRINT, and READ.
- Numeric expressions with unary `+`, `-`, `NOT`; arithmetic `+ - * /`; comparisons `= == <> != < <= > >=`; and logical AND/OR. Array designators use parentheses, e.g. `data(i)`.
- `PRINT("text", expression, ...)` writes values separated by no implicit delimiter and ends with a newline. `READ(variable, ...)` reads scalar variables from standard input.
- Optional shared-runtime expressions `ARG_COUNT()` and `DATETIME_NOW()` map directly to `rb_args_count()` and `rb_datetime_now()`. `ARG(index)` maps to `rb_args_get(index)` only as a PRINT item.
- JSON intrinsics map to `rb_json_*`: `JSON_READ_FILE(path, out, capacity)`, `JSON_WRITE_FILE(path, json)`, `JSON_WRITE_STRING_FILE(path, key, value)`, `JSON_GET_STRING(json, key, out, capacity)`, `JSON_GET_NUMBER(json, key, realOrIntegerTarget)`, `JSON_GET_BOOLEAN(json, key, integerOrByteTarget)`, and `JSON_ENCODE_STRING(input, out, capacity)`.
- Crypto intrinsics map to `rb_crypto_*`: `CRYPTO_SHA1(input, length, output, capacity)`, `CRYPTO_SHA224(...)`, `CRYPTO_SHA256(...)`, `CRYPTO_BASE64_ENCODE(input, length, output, capacity)`, `CRYPTO_BASE64_DECODE(input, output, capacity, decodedLengthTarget)`, `CRYPTO_HEX_ENCODE(...)`, `CRYPTO_HEX_DECODE(...)`, and `CRYPTO_CRC32(input, length)`.
- JSON/text arguments are string literals or declared BYTE arrays; crypto byte input accepts a string literal or BYTE array. All output buffers are declared BYTE arrays. Length/capacity values are converted to `size_t`; decode's output length is copied to an INTEGER or ADDRESS. Number/boolean JSON getters store through a generated correctly typed temporary and return the runtime helper's status. Calls return the underlying runtime result; payload length for hash/encode inputs is explicit and excludes any terminating NUL.
- `Samples\RuntimeIntrinsics.plm` exercises every mapping using `Samples\sample.json`. The generated C requires the shared runtime implementations at link time; no runtime is duplicated in this core.
- `Samples\sum.plm` is the runnable stdin/stdout sample; `Samples\sum.generated.c` is the runtime-composed output. From the repository root, compile with `cl /nologo /std:c11 /W4 /WX /Fe:PlmCore\Samples\sum.exe PlmCore\Samples\sum.generated.c`, then run with `'5' | .\PlmCore\Samples\sum.exe`.


## Deliberate limits

This is not a complete PL/M compiler. Procedure parameters/results, local declarations, structures, pointers/indirect addressing, macros, inline assembly, strings as values, and other PL/M dialect extensions are rejected with source line/column diagnostics. READ accepts scalar targets only. ADDRESS is represented by `uintptr_t`; pointer operations are not implemented. Declare all variables at file scope, and use only one main DO block. Unsupported lexical characters and unterminated comments/strings also produce `LanguageSyntaxException` diagnostics.

`GenerateC` emits declarations, prototypes, functions, and `main`; it includes only the standard headers required by the accepted source. Generated C targets C11. Use a C compiler with `<stdint.h>` support; link the platform's standard C runtime.
