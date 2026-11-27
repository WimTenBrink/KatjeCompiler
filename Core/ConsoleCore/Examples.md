# ConsoleCore examples

## c

```c
int main(void) { rb_console_write_text("Hello from ConsoleCore"); rb_console_newline(); return 0; }
```

## pascal

```pascal
program ConsoleExample;
begin
  writeln('Hello from ConsoleCore');
end.
```

## fortran77-bounded

```fortran
      PROGRAM CONSOLEEXAMPLE
      PRINT *, 'Hello from ConsoleCore'
      END PROGRAM CONSOLEEXAMPLE
```

## algol60-bounded

```algol
BEGIN
    PRINT("Hello from ConsoleCore");
END.
```

## compact-forth-79

```forth
: GREETING 42 . CR ;
GREETING
```

## portable-b

```b
print(42);
```

## small-bcpl-block

```bcpl
PRINT 42
```

## cobol

```cobol
IDENTIFICATION DIVISION.
PROGRAM-ID. CONSOLEEXAMPLE.
PROCEDURE DIVISION.
DISPLAY "Hello from ConsoleCore".
STOP RUN.
```

## plm-bounded

```plm
DO;
    PRINT("Hello from ConsoleCore", 42);
END;
```

## modula-2-bounded

```modula2
MODULE ConsoleExample;
IMPORT InOut;
BEGIN
  InOut.WriteString("Hello from ConsoleCore");
  InOut.WriteLn;
END ConsoleExample.
```

## sql-c11-bounded

```sql
PRINT 'Hello from ConsoleCore';
```

## ratfor-c11

```ratfor
rb_console_write_text("Hello from ConsoleCore");
rb_console_newline();
```

## javascript-procedural-c11

```javascript
console.log("Hello from ConsoleCore");
```

## tcl-procedural-c11

```tcl
puts "Hello from ConsoleCore"
```

## awk-bounded

```awk
BEGIN { print "Hello from ConsoleCore" }
```
