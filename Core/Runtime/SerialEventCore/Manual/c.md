# SerialEventCore for C

After opening a port with `rb_serial_open`, register a parameterless callback with `rb_serial_event_bind`, then use `rb_serial_event_poll(handle, timeout_ms)`. A return of 1 indicates data and dispatches the callback synchronously on the polling thread. Read the current handle and text through `rb_serial_event_current_handle()` and `rb_serial_event_current_text()`. `rb_serial_event_unbind()` clears the callback.

The API is text-oriented; data is delivered in bounded chunks and is not message-framed. Polling is not a background worker.
