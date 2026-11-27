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
