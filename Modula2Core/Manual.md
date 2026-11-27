# Modula-2 bounded subset manual

This standalone `ILanguageCore` implements a deliberately bounded, case-insensitive Modula-2-inspired source subset and emits C11. Files use `.mod`. Comments are nested `(* ... *)` comments or `//` line comments.

## Supported module structure

A source file has `MODULE Name;`, an optional `IMPORT InOut, RealInOut, MathLib0;`, then optional CONST, TYPE, VAR and zero-argument PROCEDURE declarations, followed by `BEGIN ... END Name`. Procedure bodies may be enclosed in BEGIN/END or consist directly of statements. Module and procedure END names are checked.

CONST accepts numeric, string, and boolean literals. TYPE supports aliases, INTEGER subranges (`0..10` represented as `int32_t`), fixed arrays (`ARRAY [lower..upper] OF type`), and RECORD fields. Enumeration types use `(Red, Green, Blue)`; generated enumerators are qualified by the type name to prevent C collisions. Built-in declaration types are INTEGER, CARDINAL, REAL, BOOLEAN, and CHAR.

Statements include assignment (`:=`), zero-argument procedure calls, IF/ELSIF/ELSE, CASE with literal/constant/enum labels and optional ELSE, WHILE, REPEAT/UNTIL, FOR with optional BY step, LOOP, and EXIT/EXIT WHEN. Expressions include literals, variable/record/array designators, unary operators, arithmetic, comparisons (`#` means not-equal), AND/OR, DIV, and MOD.

## Standard library mappings

Import a module before using it. InOut maps WriteString, WriteInt (optional width), WriteLn, and ReadInt to the shared `rb_console_*` runtime; RealInOut maps WriteReal (optional precision) and ReadReal. MathLib0 maps Sqrt, Sin, Cos, Tan, Arctan/Atan, Exp, Ln, Log, and Abs to the corresponding `rb_math_*` functions.

Optional shared-runtime names `ARG_COUNT()` and `DATETIME_NOW()` map to `rb_args_count()` and `rb_datetime_now()`; `DATETIME_FORMAT_VALUE(epoch, format, utc)` returns a formatted date/time string using the C `strftime` format syntax (`utc` is 1 for UTC and 0 for local time). It can be passed directly to `InOut.WriteString`. `ARG(index)` maps to `rb_args_get(index)` only as an `InOut.WriteString` argument. JSON intrinsics map to `rb_json_*`: `JSON_READ_FILE(path, out, capacity)`, `JSON_WRITE_FILE(path, json)`, `JSON_WRITE_STRING_FILE(path, key, value)`, `JSON_GET_STRING(json, key, out, capacity)`, `JSON_GET_NUMBER(json, key, realTarget)`, `JSON_GET_BOOLEAN(json, key, integerTarget)`, and `JSON_ENCODE_STRING(input, out, capacity)`. Crypto intrinsics map to `rb_crypto_*`: `CRYPTO_SHA1(input, length, output, capacity)`, `CRYPTO_SHA224(...)`, `CRYPTO_SHA256(...)`, `CRYPTO_BASE64_ENCODE(input, length, output, capacity)`, `CRYPTO_BASE64_DECODE(input, output, capacity, decodedLengthTarget)`, `CRYPTO_HEX_ENCODE(...)`, `CRYPTO_HEX_DECODE(...)`, and `CRYPTO_CRC32(input, length)`.

For JSON/text pointers use string literals or `ARRAY OF CHAR` variables. Crypto byte input accepts the same; output buffers must be `ARRAY OF CHAR`. Provide explicit byte lengths for hash/encode/CRC operations (not including a C terminator); capacities and lengths are converted to `size_t`. Decode output length is copied to an INTEGER/CARDINAL/BOOLEAN variable. Getter targets are stored using generated correctly typed temporaries. Intrinsic calls return the underlying runtime helper's result; no helper implementation is duplicated here. `Samples\RuntimeIntrinsics.mod` and `Samples\sample.json` exercise all mappings and require the shared runtime at link time. Only required C headers and helper prototypes are emitted.


## Deliberate limits

This is not a complete ISO Modula-2 implementation. Procedure parameters/results and local declarations, pointers, sets, variant records, dynamic arrays, open arrays, nested procedures, exception handling, arbitrary library modules, and advanced standard-library routines are not supported. CASE labels must be discrete constants; ranges and non-constant labels are rejected. Subrange limits are represented by C integer types and are not dynamically range-checked. Arrays must declare a zero lower bound; non-zero array bounds are diagnosed rather than silently miscompiled.
Unsupported tokens and syntax produce `LanguageSyntaxException` with line/column information rather than silently dropping source constructs.

Generated output is C11 and uses the selected shared runtime helpers. The `.mod` extension is registered in KatjeCompiler and `FacePage.slnx`.
