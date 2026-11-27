```modula2
MODULE FloatingPointExample;
IMPORT InOut;
TYPE TextBuffer = ARRAY [0..31] OF CHAR;
VAR Text: TextBuffer;
    Status: INTEGER;
BEGIN
  Status := FORMAT_REAL(3.14159, 6, Text, 32);
  InOut.WriteString(Text);
  InOut.WriteLn;
END FloatingPointExample.
```
