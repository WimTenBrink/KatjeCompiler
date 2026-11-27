# NetworkEventCore for Pascal

Create a TCP listener with `NetListen(port)`, then register it with `NetworkEventWatch(listener)`. Bind parameterless procedures to `NETWORK_EVENT_CONNECTED`, `NETWORK_EVENT_DATA`, and `NETWORK_EVENT_DISCONNECTED` using `NetworkEventBind(code, Handler)`. `NetworkEventPoll(timeoutMilliseconds)` waits at most the requested time (0..600000 ms), dispatches one event on the caller thread, and returns its code or zero. Read `NetworkEventClient()` and `NetworkEventText()` inside a handler. Unbind with `NetworkEventUnbind(code)`.

TCP is a byte stream; a poll returns one received chunk, not a complete application message. Add framing in your protocol (for example, newline delimiters). The listener and accepted client connections use NetworkCore handles; close the listener with `NetClose` after the event loop ends.
