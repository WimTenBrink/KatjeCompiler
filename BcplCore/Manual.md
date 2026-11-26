# Small BCPL-Block Manual

This is a deliberately small classic block-language subset, not full BCPL.

## Statements

- `LET name = expression`
- `name := expression`
- `PRINT expression`
- `IF expression THEN statement`
- `WHILE expression DO statement`
- `BEGIN statement; statement END`
- Semicolons separate statements where used; trailing semicolons are optional before `END`.

## Expressions

Decimal integers, names, parentheses, unary `-`/`+`/`!`, and `+ - * / % = ~= < <= > >= & |` are supported. `/` and `%` use integer semantics; division or modulo by zero reports a runtime error. Names introduced by `LET` or assignment are program-wide globals; reading a name that is never introduced produces a source-positioned language diagnostic.

## Ambiguous/unsupported features

Vector `!` memory syntax, labels, switches, value procedures, package/system declarations, and historical operator spellings outside this list are unsupported. Unsupported syntax produces a positioned diagnostic.

## Output

Output uses `rb_console_write_number` and `rb_console_newline` from the shared Console runtime.

## Smoke test

```bcpl
LET X = 40;
LET Y = X + 2;
IF X < Y THEN PRINT Y;
WHILE X < Y DO BEGIN
  X := X + 1
END
PRINT X
```
