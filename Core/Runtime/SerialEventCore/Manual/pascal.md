# SerialEventCore for Pascal

Open and configure a port with SerialCore first. Register a parameterless procedure using `SerialEventBind(Handler)`, then call `SerialEventPoll(handle, timeoutMilliseconds)` to wait for incoming text. It returns 1 and dispatches the handler on the polling thread when data arrives, otherwise 0. Read `SerialEventCurrentHandle()` and `SerialEventText()` inside the callback. Remove the handler with `SerialEventUnbind()`.

This API is text-oriented and returns received chunks, not protocol-framed messages. Polling does not create a background thread.
