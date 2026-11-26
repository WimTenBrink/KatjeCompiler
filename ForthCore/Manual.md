# CompactForth79 Manual

CompactForth79 is a deliberately small Forth-79-inspired subset. It is not a claim of Forth-79 conformance.

## Lexical rules

Integer literals are decimal. Names are case-insensitive words. `\\` starts an end-of-line comment; parenthesized comments are supported. Separate words by whitespace.

## Definitions

- `10 CONSTANT LIMIT` defines an integer constant.
- `: SQUARE DUP * ;` defines a word.

## Built-in words

- Stack: `DUP`, `DROP`, `SWAP`, `OVER`
- Arithmetic: `+`, `-`, `*`, `/`, `MOD`
- Output: `.`, `CR`
- Conditionals: `IF`, `ELSE`, `THEN`
- Loop: `BEGIN`, `UNTIL`

Only these words and user definitions/constants are supported. Unsupported words are diagnosed explicitly.

## Generated C

`GenerateC` emits a standalone C source file. Forth integers use `int64_t`. `.` prints a value without a trailing newline; `CR` prints a newline.

## Stack behavior

The parser emits source-positioned diagnostics for malformed constructs and unsupported words. Static stack-depth checks report underflow for operations that require more operands. Mismatches created by runtime-calculated control flow are diagnosed when their reachable static paths can be established.

## Smoke test

```forth
10 CONSTANT LIMIT
: TWICE DUP + ;
1 4 + TWICE . CR
5 DUP 5 = IF 42 . ELSE 0 . THEN CR
BEGIN 3 1 - DUP . DUP 0 = UNTIL
```

Compile generated C with `gcc -std=c11` where GCC is available.
