# IntegersCore runtime for Modula-2

This reference documents the IntegersCore runtime as exposed to the Modula-2 language core ('modula-2-bounded'). Its language-specific names, signatures, generated C mappings, and example are listed below. Runtime helpers are included only when referenced by the program.

The `integers` runtime adds checked decimal parsing and bounded formatting for signed and unsigned 64-bit values. Parsing requires a complete base-10 integer (surrounding whitespace is allowed), rejects overflow, and does not change the output value on failure. Unsigned parsing also rejects negative input.

## Native methods and types

PL/M uses `INT64`/`UINT64`; Modula-2 uses `INTEGER64`/`CARDINAL64`. These languages and RATFOR expose `PARSE_INT64`, `PARSE_UINT64`, `FORMAT_INT64`, and `FORMAT_UINT64`. BASIC and Pascal provide language-specific conversion names. C calls `rb_integer_parse_i64/u64` and `rb_integer_format_i64/u64`.

## C example

```c
int64_t value;
char text[32];
if (rb_integer_parse_i64("-922337203685477580", &value) &&
    rb_integer_format_i64(value, text, sizeof text)) {
    /* text contains the checked decimal value */
}
```

The caller owns every output buffer and supplies its capacity. Check the returned status before using an output value.
