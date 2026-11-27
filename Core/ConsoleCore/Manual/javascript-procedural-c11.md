# ConsoleCore runtime for JavaScript

This reference documents the ConsoleCore runtime as exposed to the JavaScript language core ('javascript-procedural-c11'). Its language-specific names, signatures, generated C mappings, and example are listed below. Runtime helpers are included only when referenced by the program.

ConsoleCore adds portable C standard-input/output helpers to generated programs whenever a language binding is available and the program references them. SQLite also depends on ConsoleCore for tab-separated query output. See [native-language examples](../../RuntimeCore/LanguageExamples.md#consolecore) for the frontends currently mapped to these helpers and their native output syntax.

## API

| C API | Behavior |
|---|---|
| `rb_console_write_text(const char *text)` | Writes text to standard output; a null pointer writes an empty string. |
| `rb_console_write_number(double value)` | Writes a number using `%.15g`; does not append a newline. |
| `rb_console_newline(void)` | Writes a newline and flushes standard output. |
| `rb_console_read_line(char *buffer, size_t capacity)` | Reads one line into the supplied buffer, strips trailing CR/LF, returns nonzero on success. |
| `rb_console_read_token(char *buffer, size_t capacity)` | Skips leading whitespace and reads one whitespace-delimited token; returns zero on EOF, invalid arguments, or a token too large for the buffer. |
| `rb_console_read_number(double *value)` | Reads a complete line and parses one number with `strtod`; returns nonzero only when the non-whitespace input is a valid number. |
| `rb_console_discard_line(void)` | Consumes input through the next newline or EOF. |

The caller owns each input buffer and must pass its actual capacity. These functions use the process's standard streams, which KatjeCompiler's interactive Terminal document connects to its input/output controls.

## Example

```c
char line[128];
rb_console_write_text("Name: ");
if (!rb_console_read_line(line, sizeof line)) return 1;
rb_console_write_text("Hello, ");
rb_console_write_text(line);
rb_console_newline();
```
