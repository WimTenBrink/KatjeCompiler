# NetworkCore for BASIC

`NETOPEN(host$, port, protocol)` returns a connected handle or zero; choose `NETWORK_TCP` or `NETWORK_UDP`. `NETTIMEOUT(handle, milliseconds)` sets send/receive timeouts. `NETWRITE(handle, text$)` sends text; `NETREAD$(handle, maximumBytes)` reads up to 4095 bytes. Check `NETERROR()` after failures and call `NETCLOSE(handle)`. This is unencrypted client I/O; DNS/connect use OS behavior, and the timeout applies to socket I/O.
