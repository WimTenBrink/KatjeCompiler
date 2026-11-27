# NetworkCore for C

`rb_network_open(host, port, protocol)` returns a connected handle or zero; use `NETWORK_TCP` or `NETWORK_UDP`. `rb_network_set_timeout(handle, milliseconds)` sets send/receive timeouts. `rb_network_write(handle, text)` sends text; `rb_network_read(handle, maximumBytes)` reads up to 4095 bytes. Check `rb_network_last_error()` after failures and close with `rb_network_close(handle)`. This is unencrypted client I/O; DNS/connect use OS behavior, and the timeout applies to socket I/O.
