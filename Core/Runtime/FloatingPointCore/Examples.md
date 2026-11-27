# Floating-point runtime examples

## basic

```basic
PRINT FORMATDOUBLE$(3.14159, 6)
```

## c

```c
#include <stdio.h>
int main(void) { double value; char text[32]; if (!rb_float_parse("3.14159", &value)) return 1; if (!rb_float_format(value, 6, text, sizeof text)) return 2; puts(text); return 0; }
```

## pascal

```pascal
program FloatingPointExample;
begin
  writeln(FormatReal(3.14159, 6));
end.
```

## plm-bounded

```plm
DECLARE text(32) BYTE;
DECLARE status INTEGER;
DO;
    status := FORMAT_REAL(3.14159, 6, text, 32);
    PRINT(text);
END;
```

## modula-2-bounded

```modula2
MODULE FloatingPointExample;
IMPORT InOut;
TYPE TextBuffer = ARRAY [0..31] OF CHAR;
VAR Text: TextBuffer;
    Status: INTEGER;
BEGIN
  Status := FORMAT_REAL(3.14159, 6, Text, 32);
  InOut.WriteString(Text);
  InOut.WriteLn;
END FloatingPointExample.
```

## ratfor-c11

```ratfor
double value;
char text[32];
if (PARSE_REAL("3.14159", &value) && FORMAT_REAL(value, 6, text, sizeof text)) {
    rb_console_write_text(text);
    rb_console_newline();
}
```
