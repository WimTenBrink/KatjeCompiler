```modula2
MODULE IntegerExample;
IMPORT InOut;
VAR Value: INTEGER64;
    Status: INTEGER;
BEGIN
  Status := PARSE_INT64("42", Value);
  InOut.WriteInt(Value, 0);
  InOut.WriteLn;
END IntegerExample.
```
