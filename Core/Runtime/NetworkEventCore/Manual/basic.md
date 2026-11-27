# NetworkEventCore for BASIC

Open a listener with `NETLISTEN(port)` and register it using `NETEVENTWATCH(listener)`. Bind a BASIC line to an event with `NETEVENTBIND(eventCode, lineNumber)`. `NETEVENTPOLL(timeoutMilliseconds)` returns the first matching handler line, or zero when no event arrives or no handler is bound; dispatch it with `GOSUB` after checking the result. `NETEVENTPOLLCALLBACK(timeoutMilliseconds)` returns the event code without line dispatch. Use `NETEVENTCURRENTCODE()`, `NETEVENTCLIENT()`, and `NETEVENTTEXT$()` to inspect the event. Close the listener with `NETCLOSE`.

Events are processed only while polling. TCP is an unencrypted byte stream and returned data chunks are not message-framed.
