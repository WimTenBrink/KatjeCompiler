# NetworkCore

NetworkCore provides TCP and UDP client communication for BASIC, C, and Pascal on Windows and Linux. `NETWORK_TCP` is 1 and `NETWORK_UDP` is 2. Open a connected socket with a host, port, and protocol; write and read UTF-8 text; and close the handle when finished. At most 16 connection handles are available.

`NetTimeout(handle, milliseconds)` sets socket send/receive timeouts from 1 to 600000 ms. `NetRead` returns an empty string on timeout, orderly peer close, or failure; check `NetError()` to distinguish errors. Write returns the number of bytes sent (zero can indicate failure). Socket errors use native platform error codes. DNS lookup and initial connect use operating-system behavior and are not covered by the I/O timeout setting.

This is an unencrypted client API: it does not provide TLS, listening/server sockets, or message framing. Applications should define their own protocol and validate received data.
