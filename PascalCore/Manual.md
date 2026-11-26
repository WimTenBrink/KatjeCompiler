# Classic Pascal language reference

KatjeCompiler's Classic Pascal dialect translates supported Pascal source to portable C11, then builds that C with Clang. It does not invoke a Pascal compiler or implement Object Pascal. Translation errors include source line and column. The generated C is saved beside the Pascal source as `<project>.c`. Runtime helpers and headers are limited to those used by the translated program. Console output flushes immediately; malformed, out-of-range, or missing input and formatted output that exceeds its bounded buffer cause a clean nonzero exit.

## Program form

```pascal
program Example;
var
  radius: real;
begin
  radius := 2.0;
  writeln('Area: ', Pi * sqr(radius))
end.
```

The `program` heading is optional. A program body is a `begin ... end.` block. Declarations may appear before the body.

## Declarations and types

Supported scalar types include `integer`, `shortint`, `smallint`, `longint`, `int64`, `byte`, `word`, `cardinal`, `longword`, `qword`, `single`, `real`, `double`, `extended`, `boolean`, `char`, and `string`. `integer` maps to C `int`; the sized integer types map to the matching `<stdint.h>` types. Multiple names can share a type: `var x, y: real;`. `const` declarations accept numeric and quoted-string constants. `type` declarations support records with scalar fields, for example `type Person = record Name: string; Age: integer; end;`. Access fields with `person.Name` and `person.Age`.

## Statements

- Assignment: `name := expression`; record fields can also be assigned.
- Functions and procedures may be declared before the main program block with typed parameters and local `var` declarations. Functions return a scalar result by assigning to the function name.
- `Halt([code])` and `Exit([code])` terminate the process with the supplied status; omitted status defaults to `EXIT_SUCCESS`, and `EXIT_FAILURE` is available.
- Compound statement: `begin statement; statement end`
- Output: `write(expressions)` and `writeln(expressions)`; values are comma-separated. Numeric and string values may specify a field width (`value:width`); numeric values may also specify a decimal precision (`value:width:precision`), for example `writeln('Value: ', amount:0:4)`.
- Input: `read(name, ...)` and `readln(name, ...)` for declared scalar variables.
- Conditional: `if condition then statement [else statement]`
- Counted loop: `for name := start to finish do statement`, or use `downto`.
- Condition loop: `while condition do statement`
- Post-test loop: `repeat statements until condition`
- Empty statement: `;`

Statements in a block are separated by semicolons. Do not put a semicolon immediately before `else`.

## Expressions and operators

Expressions support numeric and string literals, variable names, parentheses, function calls, unary `+`, `-`, and `not`; arithmetic `+`, `-`, `*`, `/`, `div`, `mod`; comparisons `=`, `<>`, `<`, `<=`, `>`, `>=`; and boolean `and`, `or`.

## Math functions and constants

`sin`, `cos`, `tan`, `arctan`/`atan`, `arcsin`/`asin`, `arccos`/`acos`, `sqrt`, `sqr`, `power`/`pow`, `ln`/`log` (natural logarithm), `log10`, `exp`, `abs`, `floor`, `ceil`, `round`, `trunc`, and `pi` are available. Trigonometric functions use radians. `power(base, exponent)` returns base raised to exponent.

## Shared runtime functions

`ParamCount()` returns the number of user arguments and `ParamStr(index)` uses Pascal's 1-based argument index (index 1 is the first user argument). `JsonLoad(path)`, `JsonGet(json,key)`, `JsonEncode(text)`, and `JsonWrite(path,json)` read/write JSON and return string values where applicable. `DateTimeNow()` returns Unix epoch seconds; `DateTimeFormat(epoch,format[,utc])` formats it. `Sha1`, `Sha256`, `Base64Encode`, `Base64Decode`, `HexEncode`, `HexDecode`, and `Crc32` provide string-oriented cryptographic/encoding operations. Crypto text wrappers use bounded static buffers; treat each returned string as temporary and copy it before the next operation that uses that same helper.

## Comments

- `{ comment }` is a brace comment.
- `(* comment *)` is a parenthesized comment.
- `// comment` comments through the end of the line.

## Unsupported syntax

The current dialect reports errors for arrays, sets, files, `uses`, labels, pointers, forward/nested routines, and Object Pascal constructs (classes, methods, properties, units). Record fields can use the supported scalar types; user routines support typed by-value parameters and local scalar/record variables. String function results and `var`/`out` parameters are not supported. Only the constructs documented in this reference are translated; unsupported syntax is not silently discarded.
