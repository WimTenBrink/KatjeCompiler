# Lua procedural C11 subset

`LuaCore` implements `ILanguageCore` with extension `.lua` and translates a documented procedural Lua subset to C11. It is intended for learning and cross-language examples, not as a replacement for a Lua interpreter.

## Supported syntax

- Numeric `local name = expression` and `name = expression` assignments. Variables are represented as C `double` values and start at zero.
- `print(expression)` for numeric expressions or one quoted string literal.
- Numeric expressions with unary `-`/`not`, `+`, `-`, `*`, `/`, comparisons, `and`, and `or`; parentheses are supported.
- `if ... then ... [elseif ... then ...] [else ...] end`, `while ... do ... end`, and numeric `for name = start, finish [, step] do ... end` blocks.
- Top-level `function name(parameters) ... end` and `local function` declarations. Parameters and return values are numeric; direct calls and recursion are supported. `return` without a value returns zero. `break` is emitted as a C loop break.
- `--` line comments and newline/semicolon statement separators.

Generated C uses `stdio.h`; `print` writes one value and a newline. No shared runtime core is required for basic programs.

## Deliberate limits

Tables, strings as values, concatenation, multiple assignment/returns, closures, nested functions, generic-for loops, repeat/until, metatables, modules, standard libraries, coroutines, and arbitrary Lua features are not implemented. Strings are accepted only as a direct `print` literal. Function declarations must be at top level; function variables are numeric and local to the function, and Lua global-variable semantics are not modeled. Unsupported statements and invalid function calls are reported as source diagnostics.

## Example

```lua
local limit = 3
function square(value)
    return value * value
end
for i = 1, limit do
    print(square(i))
end
```
