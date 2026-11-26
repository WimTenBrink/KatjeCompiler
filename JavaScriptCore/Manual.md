# JavaScript procedural C11 subset

`JavaScriptCore` implements `ILanguageCore` for `.js` and `.mjs` files and emits C11 for the deliberately bounded `javascript-procedural-c11` language subset. This is a translator, not a JavaScript engine.

## Supported syntax

- `var`, `let`, and `const` declarations. Initializers infer one of `double`, `const char *`, or a boolean stored as `int`. Uninitialized `var`/`let` variables default to numeric zero.
- Homogeneous, nonempty initialized arrays such as `const scores = [2, 4, 6]`, with fixed C storage and indexed reads/writes. `const` arrays cannot be mutated.
- Top-level `function name(numberParameters) { ... }` declarations. Parameters and return values are numeric; a bare return yields zero.
- Arithmetic, comparisons, logical operators, assignments, `if`/`else`, `while`, C-style `for`, `switch`/`case`/`default`, `return`, `break`, and `continue`. Control-flow bodies must be braced.
- `console.log(...)` and `print(...)` accept comma-separated numeric, boolean, or string values. `readline()` reads one line into a bounded local buffer and returns a string value. Add semicolons to statements.
- `true`/`false`, line and block comments, decimal and exponent numeric literals, and single- or double-quoted string literals.

Strings are represented as `const char *`; booleans are represented as C integer values and print as `true`/`false`. Switch expressions and labels are numeric or boolean. Array elements must have one consistent scalar type. Generated output routes all terminal operations through `rb_console_*`; the composed ConsoleCore runtime flushes stdout immediately on each write/newline call. Only declarations for helpers actually used are emitted, with `static` signatures compatible with that runtime.

## Unsupported syntax

Classes, `new`, `this`, prototype access, nested functions/closures (including closures capturing mutable outer state), arrow functions, objects, modules, async/await, exceptions, dynamic dispatch, string coercion/concatenation, and heterogeneous or nested arrays are unsupported. These are diagnosed rather than silently translated. Functions are top-level and cannot capture variables from `main` or another function.

## Build and run the sample

`Samples/hello.js` exercises stdin through `readline()` and stdout through `print()`/`console.log()`. `Samples/hello.generated.c` is its runtime-composed, runnable C11 output. From the repository root, compile and run it with MSVC:

```powershell
cl /nologo /std:c11 /W4 /WX /Fe:JavaScriptCore\Samples\hello.exe JavaScriptCore\Samples\hello.generated.c
'Ada' | .\JavaScriptCore\Samples\hello.exe
```

Build `Samples/JavaScriptCore.Sample.csproj` to print translated C source, or select JavaScriptCore and ConsoleCore in a KatjeCompiler project to compile the source directly.
