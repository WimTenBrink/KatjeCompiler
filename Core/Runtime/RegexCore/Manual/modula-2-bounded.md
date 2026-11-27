# RegexCore runtime for Modula-2

This reference documents the RegexCore runtime as exposed to the Modula-2 language core ('modula-2-bounded'). Its language-specific names, signatures, generated C mappings, and example are listed below. Runtime helpers are included only when referenced by the program.

The `regex` runtime implements a deliberately bounded literal/prefix matcher rather than a full regular-expression engine. `REGEX_MATCH(text, pattern)` tests whether the complete input matches the supported pattern form; `REGEX_SEARCH(text, pattern)` searches for the supported pattern within the input. C uses `rb_regex_match` and `rb_regex_search`; PL/M, Modula-2, and RATFOR expose the `REGEX_*` intrinsic names.

## C example

```c
int exact = rb_regex_match("hello", "hello");
int found = rb_regex_search("hello world", "world");
```

Inputs are NUL-terminated text. Results are integer truth values. Pattern syntax and matching limits are intentionally narrower than POSIX or PCRE; see the runtime implementation before relying on advanced metacharacters.
