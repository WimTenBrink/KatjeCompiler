# 64-bit integer runtime examples

## basic

```basic
LET status = FORMATINT64$(42, output$, 32)
PRINT output$
```

## c

```c
#include <stdint.h>
#include <stdio.h>
int main(void) { int64_t value; char text[32]; if (!rb_integer_parse_i64("42", &value)) return 1; if (!rb_integer_format_i64(value, text, sizeof text)) return 2; puts(text); return 0; }
```

## pascal

```pascal
program IntegerExample;
var value: Int64;
begin
  if ParseInt64('42', value) then writeln(value);
end.
```

## plm-bounded

```plm
DECLARE value INT64;
DECLARE text(32) BYTE;
DECLARE status INTEGER;
DO;
    status := PARSE_INT64("42", value);
    status := FORMAT_INT64(value, text, 32);
    PRINT(text);
END;
```

## modula-2-bounded

```modula2
MODULE IntegerExample;
IMPORT InOut;
VAR Value: INTEGER64;
    Status: INTEGER;
BEGIN
  Status := PARSE_INT64("42", Value);
  InOut.WriteInt(Value, 0);
  InOut.WriteLn;
END IntegerExample.
```

## ratfor-c11

```ratfor
int64_t value;
char text[32];
if (PARSE_INT64("42", &value) && FORMAT_INT64(value, text, sizeof text)) {
    rb_console_write_text(text);
    rb_console_newline();
}
```
