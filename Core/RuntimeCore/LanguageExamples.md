# RuntimeCore native-language examples

This guide shows the native syntax currently mapped by each language frontend to shared runtime APIs. Runtime functions are available automatically when a binding exists for the active language, and generated C includes only referenced helpers. The snippets are source fragments and belong in the indicated language's program body unless a complete program is shown. C source can call the documented C APIs directly. An API not listed for a language has no native binding in that frontend yet. For runnable examples organized by every supported language, see [ExamplesByLanguage.md](ExamplesByLanguage.md).

## Current native bindings

| Runtime core | Language cores with native bindings |
|---|---|
| ArgumentsCore | BASIC, C, Pascal, PL/M, Modula-2, RATFOR |
| ConsoleCore | C, Pascal, Fortran 77, ALGOL 60, Forth, B, BCPL, COBOL, PL/M, Modula-2, SQL, RATFOR, JavaScript, Tcl |
| CryptoCore | BASIC, C, Pascal, PL/M, Modula-2, RATFOR |
| CsvCore | C API; SQL's STREAM/query syntax is a separate SQL pipeline implementation |
| DateTimeCore | BASIC, C, Pascal, PL/M (current-time only), Modula-2, RATFOR |
| FileCore | C API; SQL STREAM may read a named input file |
| GraphicsCore | BASIC, C, and Pascal native bindings; BASIC's existing drawing statements use its compatibility framebuffer |
| AudioCore | C and Pascal; SDL2 tone playback, MIDI format-0/1 playback, and format-0 MIDI generation |
| ChartCore | BASIC, C, and Pascal |
| EventCore | BASIC numbered `GOSUB` handlers, C callbacks, and Pascal parameterless procedures |
| KeyboardCore | BASIC, C, and Pascal |
| MouseCore | BASIC, C, and Pascal; positions follow the GraphicsCore origin |
| SysInfoCore | BASIC, C, and Pascal; read-only system, IPv4 interface, and disk-root information |
| DiskCore | BASIC, C, and Pascal; root enumeration and handle-based wildcard/attribute searches |
| NetworkCore | BASIC, C, and Pascal; TCP/UDP clients plus nonblocking TCP server listeners |
| NetworkEventCore | BASIC line handlers, C callbacks, and Pascal procedures; connected/data/disconnected events are dispatched while polling |
| SerialCore | BASIC, C, and Pascal; serial discovery and 8N1 text I/O |
| SerialEventCore | C and Pascal callbacks for incoming text on open serial handles; BASIC binding not yet available |
| ThreadingCore | C and Pascal worker procedures, CPU affinity, and queued worker-to-main events; thread API does not spawn processes |
| JsonCore | BASIC, C, Pascal, PL/M, Modula-2, RATFOR |
| MathCore | BASIC, C, Pascal, Modula-2 |
| SQLiteCore | C, Pascal, and COBOL; prepared statements and bound parameters; database-record directives generate tables. SQLCore remains an independent in-process SQL pipeline, not SQLite |
| Integer types | C, BASIC, Pascal, PL/M, Modula-2, RATFOR |
| Floating-point types | C, BASIC, Pascal, PL/M, Modula-2, RATFOR |
| Boolean values | C, BASIC, Pascal, PL/M, Modula-2, RATFOR |
| String values | C, BASIC, Pascal, PL/M, Modula-2, RATFOR |
| Regular expressions | C, PL/M, Modula-2, RATFOR |
| Seedable random values | C, BASIC, Pascal, PL/M, Modula-2, RATFOR |
| Lua procedural subset | C standard library output; no shared runtime bindings |
| Rexx procedural subset | C standard library output; no shared runtime bindings |

Lua and Rexx currently generate standard-library C output and have no native shared runtime-core bindings. AWK and Lisp output, Forth output, and BASIC console/file/graphics statements use language-specific generated code rather than the corresponding shared cores. Runtime manuals are offered only for cores that provide a binding for the selected source language.

## Integer, floating-point, boolean, string, and regex cores

C source uses the documented helper APIs directly. PL/M, Modula-2, and RATFOR expose the native names below for the same runtime helpers:

| Runtime core | Native calls in PL/M, Modula-2, and RATFOR | C API | Contract |
|---|---|---|---|
| Integer types | `PARSE_INT64(text, output)`, `PARSE_UINT64(text, output)`, `FORMAT_INT64(value, buffer, capacity)`, `FORMAT_UINT64(value, buffer, capacity)` | `rb_integer_parse_i64/u64`, `rb_integer_format_i64/u64` | Strict base-10 parsing with range checks and bounded formatting. PL/M uses `INT64`/`UINT64`; Modula-2 uses `INTEGER64`/`CARDINAL64`; RATFOR passes pointers explicitly. |
| Floating-point types | `PARSE_REAL(text, output)`, `FORMAT_REAL(value, precision, buffer, capacity)` | `rb_float_parse`, `rb_float_format` | Finite decimal values only; output precision is clamped to 1..17 significant digits. |
| Boolean values | `PARSE_BOOLEAN(text, output)`, `BOOLEAN_TEXT(value)` | `rb_boolean_parse`, `rb_boolean_format` | Accepts case-insensitive `true`/`false` and `1`/`0`; emits lowercase text. |
| String values | `STRING_LENGTH(value)`, `STRING_COPY(output, capacity, value)`, `STRING_CONCAT(output, capacity, left, right)`, `STRING_EQUALS(left, right)`, `STRING_UTF8_VALID(value)` | `rb_string_length/copy/concat/equals/utf8_valid` | Null-checked, capacity-bounded C-string helpers; concatenation output must not alias either input. UTF-8 validation rejects malformed or non-scalar encodings. PL/M buffers are BYTE arrays; Modula-2 buffers are ARRAY OF CHAR. |
| Regular expressions | `REGEX_MATCH(text, pattern)`, `REGEX_SEARCH(text, pattern)` | `rb_regex_match`, `rb_regex_search` | Bounded literal/prefix matching; this implementation is not a full regular-expression engine. |

The integer and floating-point C APIs complement Pascal's native sized scalar declarations. Existing date/time APIs accept `strftime`-style format strings; formats are interpreted by the target C runtime and may vary by platform.

## RandomCore

RandomCore uses a portable PCG32 generator with an explicit 64-bit seed. `RANDOM_RANGE(min, max)` returns an unbiased inclusive signed 32-bit value and returns zero when `min > max`; `RANDOM_REAL()` returns a value in `[0, 1)`. State access is synchronized, but reproducible output requires the same seed and call order; concurrent callers can interleave draws.

| Language | Source form |
|---|---|
| BASIC | `RANDOMSEED(42)`, `RANDOMUINT32()`, `RANDOMRANGE(-5, 5)`, `RANDOMREAL()` |
| Pascal | `RandomSeed(42)`, `RandomUInt32()`, `RandomRange(-5, 5)`, `RandomReal()` |
| PL/M, Modula-2 | `RANDOM_SEED(42)`, `RANDOM_UINT32()`, `RANDOM_RANGE(-5, 5)`, `RANDOM_REAL()` |
| RATFOR | C-style calls with the same `RANDOM_*` names |
| C | `rb_random_seed(42); rb_random_u32(); rb_random_range(-5, 5); rb_random_real();` |

BASIC's pre-existing `RND()` remains available without selecting RandomCore; the new `RANDOM*` calls use the shared, seedable runtime.

## ArgumentsCore

The executable name is excluded from argument counts. BASIC and RATFOR indices are zero-based; Pascal's `ParamStr` is one-based. PL/M and Modula-2 expose `ARG(index)` as a string only in their documented output positions.

```basic
PRINT ARGCOUNT()
IF ARGCOUNT() > 0 THEN PRINT ARGV$(0)
```

```pascal
writeln(ParamCount());
if ParamCount() > 0 then writeln(ParamStr(1));
```

```plm
PRINT("argument count: ", ARG_COUNT());
IF ARG_COUNT() > 0 THEN PRINT("first: ", ARG(0)); END;
```

```modula2
InOut.WriteInt(ARG_COUNT(), 0);
InOut.WriteLn;
IF ARG_COUNT() > 0 THEN InOut.WriteString(ARG(0)); InOut.WriteLn END;
```

```ratfor
rb_console_write_integer(ARG_COUNT(), 0);
rb_console_newline();
if (ARG_COUNT() > 0) {
    rb_console_write_text(ARG(0));
    rb_console_newline();
}
```

```c
int count = rb_args_count();
const char *first = count > 0 ? rb_args_get(0) : "";
```

The compiler initializes the argument state when these helpers are referenced from the generated entry point.

## ConsoleCore

These native forms are mapped by the listed frontends to `rb_console_*`; output helpers flush immediately. Imports and program wrappers are omitted from the short fragments. For Modula-2, include `IMPORT InOut;`.

| Language | Native source fragment |
|---|---|
| C | `rb_console_write_text("Hello"); rb_console_newline();` |
| Pascal | `writeln('Hello');` |
| Fortran 77 | `      PRINT *, 42` |
| ALGOL 60 | `PRINT(42);` |
| Forth | `42 . CR` |
| B | `print(42);` |
| BCPL | `PRINT 42` |
| COBOL | `DISPLAY "Hello".` |
| PL/M | `PRINT("Hello", 42);` |
| Modula-2 | `InOut.WriteString("Hello"); InOut.WriteLn;` |
| SQL | `PRINT 'Hello';` |
| RATFOR | `rb_console_write_text("Hello"); rb_console_newline();` |
| JavaScript | `console.log("Hello", 42);` |
| Tcl | `puts "Hello"` |

BASIC, AWK, and Lisp have native output syntax, but their current output implementation is not mapped to ConsoleCore. They do not require selecting this shared core for their own output statements.

## CryptoCore

Text conveniences return temporary strings; copy a result before another call to the same convenience wrapper. The buffer APIs are preferred for binary data. These functions are hashes/encodings, not encryption or password hashing.

```basic
PRINT SHA256$("hello")
PRINT BASE64$("hello")
PRINT HEX$("hello")
```

```pascal
writeln(Sha256('hello'));
writeln(Base64Encode('hello'));
writeln(HexEncode('hello'));
```

```plm
DECLARE digest(65) BYTE;
DECLARE status INTEGER;
DO;
    status := CRYPTO_SHA256("hello", 5, digest, 65);
END;
```

```modula2
MODULE RuntimeExample;
IMPORT InOut;
TYPE DigestBuffer = ARRAY [0..64] OF CHAR;
VAR Digest: DigestBuffer;
    Status: INTEGER;
BEGIN
  Status := CRYPTO_SHA256("hello", 5, Digest, 65);
  InOut.WriteString("SHA-256 computed");
  InOut.WriteLn;
END RuntimeExample.
```

```ratfor
unsigned char input[] = "hello";
char digest[65];
int ok;
ok = CRYPTO_SHA256(input, 5, digest, sizeof digest);
```

```c
char digest[65];
int ok = rb_crypto_sha256((const unsigned char *)"hello", 5, digest, sizeof digest);
```

C can also use the text convenience `rb_crypto_sha256_text("hello")`. PL/M and Modula-2 map SHA-1/SHA-224, Base64, hex, and CRC-32 using the same buffer-oriented intrinsic signatures.

## CsvCore

CsvCore's parsing and writing functions are currently C APIs. The SQL frontend has a separate native `STREAM`/`SELECT` pipeline syntax and does not call `rb_csv_*`.

```c
char record[] = "Ada,42";
char *fields[2];
int count = rb_csv_parse(record, ',', fields, 2);
if (count == 2) {
    rb_csv_write_field(fields[0], ',');
    rb_csv_write_delimiter(',');
    rb_csv_write_field(fields[1], ',');
    rb_csv_write_newline();
}
```

SQL source uses the pipeline syntax instead:

```sql
STREAM people FROM STDIN FORMAT CSV HEADER (name TEXT, age INTEGER);
SELECT name, age FROM people TO STDOUT FORMAT CSV HEADER;
```

## DateTimeCore

Epoch values are seconds since 1970-01-01 UTC. BASIC and Pascal provide formatting conveniences; Modula-2 can format an epoch directly with `DATETIME_FORMAT_VALUE(epoch, format, utc)` using the C `strftime` format syntax (`utc` is 1 for UTC and 0 for local time). PL/M currently exposes the current epoch only.

```basic
PRINT DATEFORMAT$(DATETIME(), "%Y-%m-%d", 1)
```

```pascal
writeln(DateTimeFormat(DateTimeNow(), '%Y-%m-%d', 1));
```

```plm
DECLARE now REAL;
DO;
    now := DATETIME_NOW();
    PRINT("UTC epoch seconds: ", now);
END;
```

```modula2
MODULE RuntimeExample;
IMPORT InOut;
VAR Now: REAL;
BEGIN
  Now := DATETIME_NOW();
  InOut.WriteString(DATETIME_FORMAT_VALUE(Now, "%Y-%m-%d %H:%M:%S", 0));
  InOut.WriteLn;
END RuntimeExample.
```

```ratfor
double now;
char stamp[32];
now = DATETIME_NOW();
if (DATETIME_FORMAT(now, "%Y-%m-%d", stamp, sizeof stamp, 1)) {
    rb_console_write_text(stamp);
    rb_console_newline();
}
```

```c
double now = rb_datetime_now();
char stamp[32];
if (rb_datetime_format(now, "%Y-%m-%d", stamp, sizeof stamp, 1)) {
    rb_console_write_text(stamp);
    rb_console_newline();
}
```

This C fragment also uses ConsoleCore; both cores are included automatically when their APIs are used. C can also call `rb_datetime_parse_iso8601(text, &epoch)`, `rb_time_sleep_ms(milliseconds)`, and `rb_time_elapsed_ms()`; these lower-level APIs do not have native bindings in the other listed frontends.

## FileCore

FileCore's channel API is currently available to direct C source. The SQL pipeline can read a named file using its legacy `STREAM` form; the stdin form does not close or consume ownership of stdin. The C example also uses ConsoleCore, which is included automatically when its APIs are used.

```c
char line[256];
if (rb_file_open(1, "notes.txt", "I")) {
    while (rb_file_read_line(1, line, sizeof line)) {
        rb_console_write_text(line);
        rb_console_newline();
    }
    (void)rb_file_close(1);
}
```

```sql
STREAM sales (region TEXT, amount REAL) FROM "sales.csv" FORMAT CSV HEADER;
SELECT region, SUM(amount) AS total FROM sales GROUP BY region;
```

BASIC's `OPEN`/`CLOSE` and file-print statements use its compatibility runtime, not FileCore.

## GraphicsCore

GraphicsCore exposes bottom-left-coordinate drawing APIs to BASIC, C, and Pascal. Positive X points right and positive Y points up; `GRAPHICSORIGIN`/`GraphicsSetOrigin`/`rb_graphics_set_origin` move the logical zero point. SDL windows are not resizable, and `rb_graphics_save_png` writes an 8-bit indexed PNG.

```c
if (rb_graphics_init()) {
    rb_graphics_clear(0);
    rb_graphics_line(0, 0, 200, 120, 15);
    rb_graphics_present();
    rb_graphics_wait();
    rb_graphics_close();
}
```

BASIC's existing drawing statements retain their compatibility framebuffer; `GRAPHICSORIGIN(x,y)` updates both it and GraphicsCore.

## AudioCore

AudioCore is available to C and Pascal and requires SDL2 development files at build time plus an audio device at run time. It plays synchronous sine-wave tones and MIDI format 0/1 notes; its built-in synthesizer ignores instrument programs and effects. Generated MIDI format-0 files support up to 256 notes and are written only when saved.

```c
if (!rb_audio_beep(880, 150, 100)) return 1;
if (!rb_audio_midi_begin("effect.mid", 120)) return 2;
if (!rb_audio_midi_note(0, 72, 110, 0, 180) ||
    !rb_audio_midi_note(0, 76, 110, 180, 180)) {
    rb_audio_midi_cancel();
    return 3;
}
if (!rb_audio_midi_save()) return 4;
if (!rb_audio_play_midi("effect.mid")) return 5;
return rb_audio_close() ? 0 : 6;
```

```pascal
if not AudioBeep(880, 150, 100) then Halt(1);
if AudioMidiBegin('effect.mid', 120) then begin
  AudioMidiNote(0, 72, 110, 0, 180);
  AudioMidiNote(0, 76, 110, 180, 180);
  if AudioMidiSave() then AudioPlayMidi('effect.mid');
end;
AudioClose();
```

## ChartCore

ChartCore is available to BASIC, C, and Pascal. Set X/Y ranges and interval counts, select `line`, `bar`, or `column`, add palette-colored named series and X/Y values, then draw. The chart initializes GraphicsCore if needed, draws labeled axes and a legend, and can save the indexed framebuffer as an 8-bit PNG. The ChartCore project references only RuntimeCore; generated C composes with GraphicsCore's symbols without a declared core dependency.

## JsonCore

BASIC and Pascal provide string-oriented builtins. PL/M, Modula-2, and RATFOR use bounded output buffers and return a status value. JSON strings and buffers must remain within their declared capacities.

```basic
LET document$ = JSONLOAD$("settings.json")
PRINT JSONGET$(document$, "user")
PRINT JSONENCODE$("a string with ""quotes""")
```

```pascal
writeln(JsonGet(JsonLoad('settings.json'), 'user'));
writeln(JsonEncode('a string with "quotes"'));
```

```plm
DECLARE document(512) BYTE;
DECLARE user(128) BYTE;
DECLARE status INTEGER;
DO;
    status := JSON_READ_FILE("settings.json", document, 512);
    status := JSON_GET_STRING(document, "user", user, 128);
END;
```

```modula2
MODULE RuntimeExample;
TYPE DocumentBuffer = ARRAY [0..511] OF CHAR;
     UserBuffer = ARRAY [0..127] OF CHAR;
VAR Document: DocumentBuffer;
    User: UserBuffer;
    Status: INTEGER;
BEGIN
  Status := JSON_READ_FILE("settings.json", Document, 512);
  Status := JSON_GET_STRING(Document, "user", User, 128);
END RuntimeExample.
```

```ratfor
char document[512];
char user[128];
int ok;
ok = JSON_READ_FILE("settings.json", document, sizeof document);
if (ok) ok = JSON_GET_STRING(document, "user", user, sizeof user);
```

```c
char document[512];
char user[128];
if (rb_json_read_file("settings.json", document, sizeof document) &&
    rb_json_get_string(document, "user", user, sizeof user)) {
    rb_console_write_text(user);
    rb_console_newline();
}
```

This C fragment also uses ConsoleCore, which is included automatically when its APIs are used. `JSON_WRITE_FILE`/`JSON_WRITE_STRING_FILE` write files; BASIC's `JSONWRITE(path,json)` and Pascal's `JsonWrite(path,json)` provide the string convenience form.

## MathCore

BASIC and Pascal map their documented math names to MathCore. Modula-2 imports `MathLib0`; C can call the API directly.

```basic
PRINT SQR(81) + SIN(0.5)
```

```pascal
writeln(sqrt(81) + sin(0.5));
```

```modula2
MODULE RuntimeExample;
IMPORT InOut, MathLib0, RealInOut;
VAR Value: REAL;
BEGIN
  Value := MathLib0.Sqrt(81.0) + MathLib0.Sin(0.5);
  InOut.WriteString("result: ");
  RealInOut.WriteReal(Value);
  InOut.WriteLn;
END RuntimeExample.
```

```c
double value = rb_math_sqrt(81.0) + rb_math_sin(0.5);
```

Angles passed to trigonometric functions are radians. The remaining language cores use their language-defined arithmetic and do not currently map math intrinsics to MathCore.

## SQLiteCore

SQLiteCore currently has a C API only. `SqlCore` is not a native SQL-to-SQLite frontend: it compiles its bounded stream/query language into C loops and does not require the SQLite amalgamation.

```c
if (!rb_sqlite_open("sample.db")) return 1;
if (rb_sqlite_exec("CREATE TABLE IF NOT EXISTS items(name TEXT);") != SQLITE_OK) return 2;
if (rb_sqlite_query("SELECT name FROM items;") != SQLITE_OK) return 3;
return rb_sqlite_close() == SQLITE_OK ? 0 : 4;
```

Avoid concatenating untrusted values into SQL; this wrapper does not bind parameters.
