```basic
10 IF EVENTINIT() = 0 THEN END
20 PRINT "Type a character; close the window to quit."
30 K$ = KEYBOARDREADCHAR$()
40 IF K$ = "" THEN GOTO 60
50 PRINT "You typed: "; K$
55 GOTO 30
60 OK = EVENTSHUTDOWN()
```
