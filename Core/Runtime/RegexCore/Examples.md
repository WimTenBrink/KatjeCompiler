# Regular-expression runtime examples

## c

```c
#include <stdio.h>
int main(void) { if (!rb_regex_search("hello world", "world")) return 1; puts("match"); return 0; }
```

## plm-bounded

```plm
DO;
    PRINT(REGEX_SEARCH("hello world", "world"));
END;
```

## modula-2-bounded

```modula2
MODULE RegexExample;
IMPORT InOut;
BEGIN
  InOut.WriteInt(REGEX_SEARCH("hello world", "world"), 0);
  InOut.WriteLn;
END RegexExample.
```

## ratfor-c11

```ratfor
rb_console_write_integer(REGEX_SEARCH("hello world", "world"), 0);
rb_console_newline();
```
