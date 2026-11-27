# StringsCore runtime for Modula-2

This reference documents the StringsCore runtime as exposed to the Modula-2 language core ('modula-2-bounded'). Its language-specific names, signatures, generated C mappings, and example are listed below. Runtime helpers are included only when referenced by the program.

The `strings` runtime provides bounded operations for NUL-terminated UTF-8 strings. It reports byte length, copies or concatenates into caller-owned buffers, compares strings, and validates UTF-8 scalar encodings. Validation rejects malformed, overlong, truncated, surrogate, and out-of-range encodings. PL/M uses BYTE buffers and Modula-2 uses `ARRAY OF CHAR` buffers; C, BASIC, Pascal, and RATFOR use their documented native forms.

## Native methods

The extended-language bindings expose `STRING_LENGTH`, `STRING_COPY`, `STRING_CONCAT`, `STRING_EQUALS`, and `STRING_UTF8_VALID`. C calls `rb_string_length`, `rb_string_copy`, `rb_string_concat`, `rb_string_equals`, and `rb_string_utf8_valid`.

## C example

```c
char greeting[64];
if (rb_string_concat(greeting, sizeof greeting, "Hello, ", "Ada") &&
    rb_string_utf8_valid(greeting)) {
    size_t bytes = rb_string_length(greeting);
}
```

Every output buffer must have the stated capacity. Concatenation output must not alias either input. String lengths are UTF-8 byte lengths, not character counts.
