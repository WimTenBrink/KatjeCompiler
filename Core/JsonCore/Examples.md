# JsonCore examples

## basic

```basic
LET document$ = "{\"user\":\"Ada\"}"
PRINT JSONGET$(document$, "user")
```

## c

```c
#include <stdio.h>
int main(void) {
    char value[64];
    if (!rb_json_get_string("{\"user\":\"Ada\"}", "user", value, sizeof value)) return 1;
    puts(value);
    return 0;
}
```

## pascal

```pascal
program JsonExample;
begin
  writeln(JsonGet('{"user":"Ada"}', 'user'));
end.
```

## plm-bounded

```plm
DECLARE document(64) BYTE;
DECLARE user(32) BYTE;
DECLARE status INTEGER;
DO;
    status := JSON_GET_STRING("{\"user\":\"Ada\"}", "user", user, 32);
    PRINT("User: ", user);
END;
```

## modula-2-bounded

```modula2
MODULE JsonExample;
IMPORT InOut;
TYPE UserBuffer = ARRAY [0..31] OF CHAR;
VAR User: UserBuffer;
    Status: INTEGER;
BEGIN
  Status := JSON_GET_STRING("{\"user\":\"Ada\"}", "user", User, 32);
  InOut.WriteString(User);
  InOut.WriteLn;
END JsonExample.
```

## ratfor-c11

```ratfor
char user[32];
if (JSON_GET_STRING("{\"user\":\"Ada\"}", "user", user, sizeof user)) {
    rb_console_write_text(user);
    rb_console_newline();
}
```

## awk-bounded

```awk
BEGIN { print JSONGET$("{\"user\":\"Ada\"}", "user") }
```
