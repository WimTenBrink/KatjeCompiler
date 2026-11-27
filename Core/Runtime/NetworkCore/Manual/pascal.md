# NetworkCore for Pascal

`NetOpen(host, port, protocol)` returns a connected handle or zero; choose `NETWORK_TCP` or `NETWORK_UDP`. `NetTimeout(handle, milliseconds)` sets send/receive timeouts. `NetWrite(handle, text)` sends text; `NetRead(handle, maximumBytes)` reads up to 4095 bytes. Check `NetError()` after failures and call `NetClose(handle)`. This is unencrypted client I/O; DNS/connect use OS behavior, and the timeout applies to socket I/O.
