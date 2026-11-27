# Boolean runtime examples

## basic

```basic
PRINT BOOLEAN$(1)
```

## c

```c
#include <stdio.h>
int main(void) { int value = 0; if (!rb_boolean_parse("true", &value)) return 1; puts(rb_boolean_format(value)); return 0; }
```

## pascal

```pascal
program BooleanExample;
var value: Boolean;
begin
  if ParseBoolean('true', value) then writeln(BooleanToString(value));
end.
```

## plm-bounded

```plm
DO;
    PRINT(BOOLEAN_TEXT(1));
END;
```

## modula-2-bounded

```modula2
MODULE BooleanExample;
IMPORT InOut;
BEGIN
  InOut.WriteString(BOOLEAN_TEXT(1));
  InOut.WriteLn;
END BooleanExample.
```

## ratfor-c11

```ratfor
int value;
if (PARSE_BOOLEAN("true", &value)) {
    rb_console_write_text(BOOLEAN_TEXT(value));
    rb_console_newline();
}
```
