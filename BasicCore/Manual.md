# KatjeCompiler Language Core Manual

`BasicLanguageCore` adapts the KatjeCompiler parser and C11 emitter to the shared `ILanguageCore` interface. It supplies the `.bas` extension, completion words, highlighting rules, language manual content, and source-to-C translation.

## Translation behavior

- `GenerateC(source)` parses the complete BASIC source and emits a standalone C11 translation unit.
- BASIC math expressions are emitted using the shared `rb_math_*` APIs. The application adds MathCore to BASIC build plans.
- `ARGCOUNT()` and `ARGV$(index)` provide zero-based command-line argument access (excluding the executable name).
- `JSONLOAD$(path)`, `JSONGET$(json,key)`, `JSONENCODE$(text)`, and `JSONWRITE(path,json)` provide bounded JSON file and string operations.
- `DATETIME()` returns Unix epoch seconds; `DATEFORMAT$(epoch,format[,utc])` formats a timestamp.
- `SHA1$(text)`, `SHA256$(text)`, `BASE64$(text)`, `BASE64DECODE$(text)`, `HEX$(text)`, `HEXDECODE$(text)`, and `CRC32(text)` use CryptoCore. SHA-1 is for compatibility; prefer SHA-256 for new integrity checks.
- The IDE enables the shared arguments, JSON, date/time, and crypto runtime modules for translated projects; unused helpers and headers are removed from generated C.
- Parse and lexical errors are converted to `LanguageSyntaxException` with a diagnostic line and column.

The supported BASIC syntax and statements are documented in the [KatjeCompiler language reference](../KatjeCompiler/BASIC_SPEC.md), which is the manual returned by this language core.
