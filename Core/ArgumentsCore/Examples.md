# ArgumentsCore examples

## basic

```basic
PRINT "Argument count: "; ARGCOUNT()
IF ARGCOUNT() > 0 THEN PRINT "First argument: "; ARGV$(0)
```

## c

```c
#include <stdio.h>
int main(void) {
    int count = rb_args_count();
    printf("Argument count: %d\n", count);
    if (count > 0) puts(rb_args_get(0));
    return 0;
}
```

## pascal

```pascal
program ArgumentsExample;
begin
  writeln('Argument count: ', ParamCount());
  if ParamCount() > 0 then writeln('First argument: ', ParamStr(1));
end.
```

## plm-bounded

```plm
DO;
    PRINT("Argument count: ", ARG_COUNT());
    IF ARG_COUNT() > 0 THEN PRINT("First argument: ", ARG(0)); END;
END;
```

## modula-2-bounded

```modula2
MODULE ArgumentsExample;
IMPORT InOut;
BEGIN
  InOut.WriteInt(ARG_COUNT(), 0);
  InOut.WriteLn;
  IF ARG_COUNT() > 0 THEN InOut.WriteString(ARG(0)); InOut.WriteLn END;
END ArgumentsExample.
```

## ratfor-c11

```ratfor
int count;
count = ARG_COUNT();
rb_console_write_integer(count, 0);
rb_console_newline();
if (count > 0) {
    rb_console_write_text(ARG(0));
    rb_console_newline();
}
```

## awk-bounded

```awk
BEGIN {
    print rb_args_count();
    print rb_args_get(0);
}
```
