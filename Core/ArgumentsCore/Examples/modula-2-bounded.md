```modula2
MODULE ArgumentsExample;
IMPORT InOut;
BEGIN
  InOut.WriteInt(ARG_COUNT(), 0);
  InOut.WriteLn;
  IF ARG_COUNT() > 0 THEN InOut.WriteString(ARG(0)); InOut.WriteLn END;
END ArgumentsExample.
```
