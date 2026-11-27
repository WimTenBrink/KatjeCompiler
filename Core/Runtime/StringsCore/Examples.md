# String runtime examples

## basic

```basic
PRINT "Valid UTF-8: "; UTF8VALID("hello")
```

## c

```c
#include <stdio.h>
int main(void) { printf("%zu bytes; valid UTF-8: %d\n", rb_string_length("hello"), rb_string_utf8_valid("hello")); return 0; }
```

## pascal

```pascal
program StringExample;
begin
  writeln('Valid UTF-8: ', Utf8Valid('hello'));
end.
```

## plm-bounded

```plm
DO;
    PRINT("UTF-8 valid: ", STRING_UTF8_VALID("hello"));
END;
```

## modula-2-bounded

```modula2
MODULE StringExample;
IMPORT InOut;
BEGIN
  InOut.WriteInt(STRING_LENGTH("hello"), 0);
  InOut.WriteLn;
END StringExample.
```

## ratfor-c11

```ratfor
rb_console_write_integer(STRING_LENGTH("hello"), 0);
rb_console_newline();
```
