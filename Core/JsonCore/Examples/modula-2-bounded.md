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
