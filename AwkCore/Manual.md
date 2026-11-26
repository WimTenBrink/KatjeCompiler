# AWK language manual (KatjeCompiler subset)

This manual describes the AWK subset currently implemented by KatjeCompiler. Each `.awk` file is translated to C and compiled with the configured C compiler. The supported syntax is intentionally limited; this is not a complete POSIX or GNU AWK implementation.

## Program structure

A program is a sequence of optional `BEGIN` and `END` blocks and record rules. A rule has an optional expression followed by an action block. The expression is evaluated once for each input line; the block runs when it is true. An action block without a pattern runs for every input line.

```awk
BEGIN { total = 0 }
{ print $0 }
END { print total }
```

Input is read one line at a time from standard input. `$0` is the current record with its line ending removed. The `NR` built-in and field references are not yet supported.

## Statements

- `print expression, expression, ...` prints the values separated by spaces and ends with a newline. String literals and `$0` print as text; arithmetic expressions and numeric variables print as numbers.
- `print` with no expressions prints the current record.
- `name = expression` assigns a numeric value to a variable.
- `if (expression) statement` conditionally executes a statement. An optional `else statement` supplies the alternative.
- `next` skips the remaining rules for the current input record. It is valid only in a record rule.
- `{ statements }` groups statements. Separate statements with a newline or semicolon.

## Expressions

Numeric literals support decimal and exponent notation. Double-quoted strings support `\\n`, `\\r`, `\\t`, `\\"`, and `\\\\` escapes. Variables are numeric. `$0` is the current input line.

Operators, from lower to higher precedence:

| Operators | Meaning |
|---|---|
| `||` | logical OR |
| `&&` | logical AND |
| `==`, `!=`, `<`, `>`, `<=`, `>=` | comparisons |
| `+`, `-` | addition and subtraction |
| `*`, `/` | multiplication and division |
| `!`, unary `-` | logical and numeric negation |

Parentheses group expressions. String literals and `$0` may be printed or compared with each other for equality; arithmetic operations require numeric values. `#` starts a comment through the end of the line.

## Example

```awk
BEGIN { count = 0 }
$0 != "" { print $0; count = count + 1 }
END { print "records:", count }
```

Run the compiled program with the input text connected to its standard input. Arrays, fields other than `$0`, regular expressions, functions, ranges, `printf`, and standard AWK variables/functions are not currently supported.
