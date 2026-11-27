# DateTimeCore examples

Each section is the complete source example for the named language binding.

## basic

```basic
PRINT "Local date and time: "; DATEFORMAT$(DATETIME(), "%Y-%m-%d %H:%M:%S", 0)
```

## c

```c
#include <stdio.h>
int main(void) {
    char stamp[64];
    if (!rb_datetime_format(rb_datetime_now(), "%Y-%m-%d %H:%M:%S", stamp, sizeof stamp, 0)) return 1;
    puts(stamp);
    return 0;
}
```

## pascal

```pascal
program DateTimeExample;
begin
  writeln(DateTimeFormat(DateTimeNow(), '%Y-%m-%d %H:%M:%S', 0));
end.
```

## plm-bounded

```plm
DECLARE now REAL;
DO;
    now := DATETIME_NOW();
    PRINT("UTC epoch seconds: ", now);
END;
```

## modula-2-bounded

```modula2
MODULE DateTimeExample;
IMPORT InOut, RealInOut;
VAR Now: REAL;
BEGIN
  Now := DATETIME_NOW();
  InOut.WriteString(DATETIME_FORMAT_VALUE(Now, "%Y-%m-%d %H:%M:%S", 0));
  InOut.WriteLn;
END DateTimeExample.
```

## ratfor-c11

```ratfor
double now;
char stamp[64];
now = DATETIME_NOW();
if (DATETIME_FORMAT(now, "%Y-%m-%d %H:%M:%S", stamp, sizeof stamp, 0)) {
    rb_console_write_text(stamp);
    rb_console_newline();
}
```

## awk-bounded

```awk
BEGIN { print rb_datetime_format_value(rb_datetime_now(), "%Y-%m-%d %H:%M:%S", 1) }
```
