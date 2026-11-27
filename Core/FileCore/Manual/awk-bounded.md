# FileCore runtime for AWK

This reference documents the FileCore runtime as exposed to the AWK language core ('awk-bounded'). Its language-specific names, signatures, generated C mappings, and example are listed below. Runtime helpers are included only when referenced by the program.

FileCore provides simple buffered file operations using the C standard library. Its functions are included automatically for supported languages when referenced. It maintains 32 channels numbered 0 through 31; each channel can have one open file at a time. See [native-language examples](../../RuntimeCore/LanguageExamples.md#filecore) for the C API and SQL named-stream form; BASIC file statements currently use a separate compatibility runtime.

## API

| C API | Behavior |
|---|---|
| `rb_file_open(int channel, const char *path, const char *mode)` | Opens or replaces a channel. Returns nonzero on success. |
| `rb_file_close(int channel)` | Closes an open channel; returns nonzero on success. |
| `rb_file_read_line(int channel, char *buffer, size_t capacity)` | Reads one line and strips trailing CR/LF; returns nonzero when a line was read. |
| `rb_file_write_text(int channel, const char *text)` | Writes text to an open channel; returns nonzero on success. It does not append a newline. |
| `rb_file_eof(int channel)` | Returns nonzero if the channel is invalid, closed, or has reached EOF. |

Supported mode strings are `I` for text read, `A` for text append, and `B` for binary read. Any other non-null mode currently opens for text write/truncate. Use a valid channel, check return values, and close each channel when finished. File paths are interpreted relative to the process working directory.

## Example

```c
char line[256];
if (!rb_file_open(1, "notes.txt", "A")) return 1;
if (!rb_file_write_text(1, "another entry")) return 2;
if (!rb_file_close(1)) return 3;
if (!rb_file_open(1, "notes.txt", "I")) return 4;
while (rb_file_read_line(1, line, sizeof line)) {
    rb_console_write_text(line);
    rb_console_newline();
}
return rb_file_close(1) ? 0 : 5;
```
