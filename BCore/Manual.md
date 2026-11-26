# Portable B-like Language Manual

This dialect is inspired by B, but is an independently defined integer-only subset. It does not implement historical B semantics.

## Syntax

- Declarations: `auto name;`
- Assignment: `name = expression;`
- Output: `print(expression);` or `print expression;`
- Conditionals: `if (expression) statement`
- Loops: `while (expression) statement`
- Blocks: `{ statement1 statement2 }`
- Functions: `name() { statements }` (integer body; `return expression;` supported)
- Calls: `name()`

## Expressions

Signed decimal integers, declared names, `()`, unary `-`/`+`/`!`, and `+ - * / % == != < <= > >= && ||` are supported. Undeclared variable reads produce source-positioned language diagnostics. Division by zero and signed division overflow are reported at runtime; modulo by zero is also rejected.

## Output and C

Output uses `rb_console_write_number` and `rb_console_newline`. Unsupported statements, operators, and malformed constructs are diagnosed with source positions. The generated C is a single translation unit with `main` and declared functions.

## Smoke test

```b
auto x;
x = 41;
if (x == 41) {
    print(x + 1);
}
```
