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
