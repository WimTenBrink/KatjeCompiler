# Rexx procedural C11 subset

`RexxCore` implements `ILanguageCore` for `.rexx`, `.rex`, and `.rx` source files. It translates a deliberately bounded, case-insensitive Rexx-style procedural subset to C11; it is not a full Rexx interpreter.

## Supported syntax

- `SAY` with quoted strings, variable names, and numeric literals. Output uses the C standard library.
- Case-insensitive variable names with Rexx-like default values (an unassigned variable initially contains its uppercase name).
- Assignment of a quoted string, another variable, or a numeric expression to a variable.
- Numeric arithmetic and comparisons in assignments and conditions. Supported operators include `+`, `-`, `*`, `/`, `=`, `==`, `\=`, `<>`, `<`, `<=`, `>`, and `>=`.
- `IF condition THEN statement`, `IF condition THEN DO ... END`, and optional `ELSE` statement or `ELSE DO ... END`.
- `DO name = start TO finish [BY step] ... END`, `DO WHILE condition ... END`, and a plain `DO ... END` grouping block.
- `EXIT` with an optional numeric status expression. Programs that reach the end return status zero.
- `/* ... */` comments.

Generated programs use only the C standard library. Variables are bounded 256-byte strings; numeric expressions convert variables using `strtod`. The supported numeric comparison behavior is not a complete implementation of Rexx's string/numeric coercion rules.

## Deliberate limits

Procedures, `CALL`, `RETURN`, `PARSE`, `PULL`, compound stems, queues, condition handlers, external commands, built-in functions, and general Rexx expression/string semantics are not implemented. `SAY` accepts separate literals, variable names, or numeric literals; calculations should be assigned first and then displayed. Control blocks use one statement per source line, and loop and condition expressions are numeric. Unsupported statements are reported rather than silently passed through.

## Example

```rexx
say "Squares:"
do i = 1 to 3
  square = i * i
  say i square
end
exit 0
```
