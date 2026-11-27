# SerialCore for BASIC

Use `SERIALPORTCOUNT()` and zero-based `SERIALPORT$(index)` to enumerate detected ports. `SERIALOPEN(port$, baud)` returns a handle or zero; common constants are `SERIAL_DEFAULT_BAUD` and `SERIAL_FAST_BAUD`. `SERIALWRITE(handle, text$)` sends text. `SERIALREAD$(handle, maximumBytes, timeoutMilliseconds)` reads at most 4095 bytes; zero timeout uses the default set by `SERIALTIMEOUT(handle, milliseconds)`. Check `SERIALERROR()` and release the handle with `SERIALCLOSE(handle)`. Ports use 8N1.
