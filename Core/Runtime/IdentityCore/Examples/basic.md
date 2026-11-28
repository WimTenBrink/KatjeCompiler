```basic
ID$ = UUID$()
IF ID$ = "" THEN PRINT "Secure random bytes are unavailable": END
PRINT "New identifier: "; ID$
PRINT "Valid format: "; UUIDVALID(ID$)
```
