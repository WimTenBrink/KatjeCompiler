# NetworkCore

NetworkCore provides connected TCP and UDP client sockets with bounded handles, text send/receive, configurable socket I/O timeouts, and last-error reporting on Windows and Linux. Protocol values are `NETWORK_TCP` (1) and `NETWORK_UDP` (2). The API supports BASIC, C, and Pascal.

TCP/UDP socket communication is unencrypted; this core does not provide TLS, server sockets, or a protocol framing layer. DNS resolution and initial connection establishment use the operating system's resolver/socket behavior; configured timeouts apply to subsequent socket send/receive operations. Check the returned handle/byte count and `NetError()` after failures, and close every successful connection.
