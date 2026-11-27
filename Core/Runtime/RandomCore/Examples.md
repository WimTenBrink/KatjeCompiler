# Random runtime examples

## basic

```basic
LET status = RANDOMSEED(42)
PRINT RANDOMRANGE(1, 6)
```

## c

```c
#include <stdio.h>
int main(void) { rb_random_seed(42); printf("%d\n", rb_random_range(1, 6)); return 0; }
```

## pascal

```pascal
program RandomExample;
begin
  RandomSeed(42);
  writeln(RandomRange(1, 6));
end.
```

## plm-bounded

```plm
DECLARE status INTEGER;
DO;
    status := RANDOM_SEED(42);
    PRINT(RANDOM_RANGE(1, 6));
END;
```

## modula-2-bounded

```modula2
MODULE RandomExample;
IMPORT InOut;
VAR Status: INTEGER;
BEGIN
  Status := RANDOM_SEED(42);
  InOut.WriteInt(RANDOM_RANGE(1, 6), 0);
  InOut.WriteLn;
END RandomExample.
```

## ratfor-c11

```ratfor
RANDOM_SEED(42);
rb_console_write_integer(RANDOM_RANGE(1, 6), 0);
rb_console_newline();
```
