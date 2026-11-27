# FloatingPointCore runtime for Modula-2

This reference documents the FloatingPointCore runtime as exposed to the Modula-2 language core ('modula-2-bounded'). Its language-specific names, signatures, generated C mappings, and example are listed below. Runtime helpers are included only when referenced by the program.

The `floating-point` runtime provides strict decimal parsing and bounded formatting for double-precision values. Parsing accepts a complete finite decimal number and rejects trailing non-whitespace text, range errors, NaN, and infinity. Formatting writes into a caller-owned buffer and reports failure if the buffer is too small; requested significant-digit precision is limited to 1 through 17.

## Native methods

Use the selected language binding for exact names and types. PL/M, Modula-2, and RATFOR expose `PARSE_REAL(text, output)` and `FORMAT_REAL(value, precision, buffer, capacity)`. C uses `rb_float_parse(text, &value)` and `rb_float_format(value, precision, buffer, capacity)`; BASIC and Pascal expose their language-specific calls.

## C example

```c
double value;
char text[32];
if (rb_float_parse("3.14159", &value) &&
    rb_float_format(value, 6, text, sizeof text)) {
    /* text now contains the bounded decimal representation */
}
```

The caller owns the output buffer and must pass its actual capacity. Use the return value to detect invalid input or insufficient output space.
