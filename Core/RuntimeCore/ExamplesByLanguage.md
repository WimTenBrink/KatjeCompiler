# RuntimeCore examples by language

This companion reference gives an example for every language registered by KatjeCompiler. It shows each frontend's currently supported subset; it does not invent function names for APIs that the frontend cannot call. If no shared runtime binding exists, the example uses the language's implemented input/output or arithmetic subset and identifies the limitation. See [LanguageExamples.md](LanguageExamples.md) for the complete runtime-to-language compatibility table and C API signatures.

## BASIC (`.bas`)

BASIC exposes argument, JSON, date/time, MathCore, system information, disk, network, serial, and string-oriented CryptoCore functions. Console, graphics, and file statements remain in its compatibility runtime.

```basic
PRINT "SHA-256: "; SHA256$("hello")
PRINT "Encoded: "; BASE64$("hello")
PRINT "UTF-8 valid: "; UTF8VALID("hello")
PRINT "Date: "; DATEFORMAT$(DATETIME(), "%Y-%m-%d", 1)
```

## C (`.c`)

C can call runtime APIs directly. This example uses CsvCore and ConsoleCore; both are included automatically when their APIs are used. SysInfoCore, DiskCore, NetworkCore, and SerialCore also expose C APIs.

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

## Classic Pascal (`.pas`)

Pascal exposes MathCore, system information, disk, network, serial, and string-oriented argument, JSON, date/time, and CryptoCore functions.

```pascal
program RuntimeExample;
begin
  writeln('SHA-256: ', Sha256('hello'));
  writeln('Base64: ', Base64Encode('hello'));
  writeln('UTF-8 valid: ', Utf8Valid('hello'));
  writeln('Today: ', DateTimeFormat(DateTimeNow(), '%Y-%m-%d', 1));
end.
```

## Fortran 77 (`.f77`, `.f`)

The supported subset provides numeric output and structured numeric logic; shared CSV, JSON, crypto, file, and math-function bindings are not implemented.

```fortran
      PROGRAM RUNTIMEEXAMPLE
      INTEGER COUNT
      COUNT = 42
      PRINT *, COUNT
      END PROGRAM RUNTIMEEXAMPLE
```

## ALGOL 60 (`.alg`)

The supported subset provides numeric output and arithmetic, but no shared CSV, JSON, or crypto functions.

```algol
BEGIN
    INTEGER count;
    count := 40 + 2;
    PRINT(count)
END.
```

## CompactForth79 (`.4th`, `.forth`)

Use the supported stack and output words; shared CryptoCore and CSV functions are not mapped.

```forth
: GREETING 42 . CR ;
GREETING
```

## B (`.b`)

The B-like subset has integer functions and shared numeric output, but does not bind CSV, JSON, or CryptoCore.

```b
auto value;
value = 40 + 2;
print(value);
```

## BCPL (`.bcpl`)

The BCPL subset uses shared numeric console output; no CSV or CryptoCore intrinsics are mapped.

```bcpl
LET VALUE = 40 + 2;
PRINT VALUE
```

## AWK (`.awk`)

The bounded AWK frontend reads stdin records. It supports `$0`, but does not currently split CSV fields or expose CsvCore/CryptoCore.

```awk
BEGIN { count = 0 }
{ print $0; count = count + 1 }
END { print "records:", count }
```

## Lisp (`.lisp`, `.lsp`)

The integer-only Lisp subset supports integer output and expression evaluation, not shared CSV/CryptoCore APIs.

```lisp
(setq total (+ 40 2))
(print total)
```

## COBOL (`.cob`, `.cbl`)

The bounded COBOL subset maps DISPLAY and ACCEPT to ConsoleCore; file handling and shared JSON/CryptoCore intrinsics are not implemented.

```cobol
IDENTIFICATION DIVISION.
PROGRAM-ID. RUNTIMEEXAMPLE.
DATA DIVISION.
WORKING-STORAGE SECTION.
01 WS-VALUE PIC 9(4) VALUE 42.
PROCEDURE DIVISION.
DISPLAY "Value: " WS-VALUE.
STOP RUN.
```

## PL/M (`.plm`)

PL/M supports bounded JSON/CryptoCore intrinsics plus shared integer, floating-point, boolean, string, and regex calls. Select the corresponding cores and ConsoleCore for this example.

```plm
DECLARE parsed INT64;
DECLARE status INTEGER;
DECLARE text(32) BYTE;
DO;
    status := PARSE_INT64("9223372036854775807", parsed);
    status := STRING_COPY(text, 32, "Katje");
    PRINT("length: ", STRING_LENGTH(text));
    PRINT("UTF-8 valid: ", STRING_UTF8_VALID(text));
    PRINT("contains: ", REGEX_SEARCH(text, "tje"));
END;
```

## Modula-2 (`.mod`)

Modula-2 maps MathLib0, bounded JSON/CryptoCore intrinsics, arguments, date/time, and shared integer, floating-point, boolean, string, and regex calls. Select the corresponding runtime cores and ConsoleCore for this example.

```modula2
MODULE RuntimeExample;
IMPORT InOut;
TYPE TextBuffer = ARRAY [0..31] OF CHAR;
VAR Parsed: INTEGER64;
    Status: INTEGER;
    Text: TextBuffer;
BEGIN
  Status := PARSE_INT64("9223372036854775807", Parsed);
  Status := STRING_COPY(Text, 32, "Katje");
  InOut.WriteInt(STRING_LENGTH(Text), 0);
  InOut.WriteString(BOOLEAN_TEXT(STRING_UTF8_VALID(Text)));
  InOut.WriteLn;
  InOut.WriteString(BOOLEAN_TEXT(REGEX_SEARCH(Text, "tje")));
  InOut.WriteLn;
END RuntimeExample.
```

## SQL pipeline (`.sql`)

SQLCore reads CSV from stdin and emits CSV to stdout without CsvCore or SQLiteCore. Pipe a CSV file into the compiled program.

```sql
STREAM sales FROM STDIN FORMAT CSV HEADER (region TEXT, amount REAL);
SELECT region, SUM(amount) AS total
FROM sales
GROUP BY region
ORDER BY total DESC
TO STDOUT FORMAT CSV HEADER;
```

## RATFOR (`.rat`, `.r`)

RATFOR maps bounded JSON/date-time/crypto functions and argument access, and uses C-style calls for integer, floating-point, boolean, string, and regex helpers. Select the corresponding cores for this example.

```ratfor
int64_t parsed;
char text[32];
int status;
status = PARSE_INT64("9223372036854775807", &parsed);
status = STRING_COPY(text, sizeof text, "Katje");
rb_console_write_integer((int)STRING_LENGTH(text), 0);
rb_console_write_integer(STRING_UTF8_VALID(text), 0);
rb_console_write_integer(REGEX_SEARCH(text, "tje"), 0);
rb_console_newline();
```

## Procedural JavaScript (`.js`, `.mjs`)

JavaScript maps `console.log`, `print`, and `readline()` to ConsoleCore, but has no native CryptoCore or CSV bindings.

```javascript
const name = readline();
console.log("Hello", name);
```

## Tcl (`.tcl`)

Tcl uses string-valued commands and maps `puts`/`gets stdin` to ConsoleCore. It does not currently bind CsvCore or CryptoCore.

```tcl
puts -nonewline "Name: "
gets stdin name
puts $name
```

## Lua (`.lua`)

The bounded Lua subset translates numeric functions and loops to C11; `print` uses the C standard library and has no shared runtime binding.

```lua
local limit = 3
function square(value)
    return value * value
end
for i = 1, limit do
    print(square(i))
end
```

## Rexx (`.rexx`, `.rex`, `.rx`)

The bounded Rexx subset supports `SAY`, string/numeric variables, numeric conditions, and `DO` loops. Output uses the C standard library, not ConsoleCore.

```rexx
say "Squares:"
do i = 1 to 3
  square = i * i
  say i square
end
exit 0
```
