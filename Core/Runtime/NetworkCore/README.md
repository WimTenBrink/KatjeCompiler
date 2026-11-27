# NetworkCore

NetworkCore provides TCP/UDP client sockets and nonblocking TCP server listeners with bounded handles, text send/receive, configurable socket I/O timeouts, and last-error reporting on Windows and Linux. `NetListen(port)` creates a listener and `NetAccept(listener)` accepts one pending client without blocking; `NetworkEventCore` adds connected/data/disconnected event dispatch. Protocol values are `NETWORK_TCP` (1) and `NETWORK_UDP` (2). The API supports BASIC, C, and Pascal.

TCP/UDP communication is unencrypted; this core does not provide TLS or protocol framing. DNS resolution and initial client connection establishment use the operating system's resolver/socket behavior; configured timeouts apply to subsequent client I/O. Use a firewall and explicit framing for server protocols. Check handles/byte counts and `NetError()` after failures, and close every successful connection and listener.
