# BooleansCore runtime for Modula-2

This reference documents the BooleansCore runtime as exposed to the Modula-2 language core ('modula-2-bounded'). Its language-specific names, signatures, generated C mappings, and example are listed below. Runtime helpers are included only when referenced by the program.

The `booleans` runtime provides strict conversion between text and boolean values. Parsing accepts case-insensitive `true`/`false` and the numeric forms `1`/`0`; surrounding whitespace is ignored. A failed parse returns zero and leaves the output value unchanged. Formatting returns the lowercase text `true` or `false`.

## Native methods

The selected language binding lists the exact method names and parameter types. PL/M, Modula-2, and RATFOR expose `PARSE_BOOLEAN(text, output)` and `BOOLEAN_TEXT(value)`. BASIC and Pascal use their language-specific equivalents. C calls `rb_boolean_parse(text, &value)` and `rb_boolean_format(value)`.

## C example

```c
int enabled = 0;
if (rb_boolean_parse(" true ", &enabled)) {
    const char *text = rb_boolean_format(enabled);
}
```

The returned formatted string is runtime-owned; copy it before retaining it across later formatting calls. Boolean values are represented as integer zero or one in generated C.
