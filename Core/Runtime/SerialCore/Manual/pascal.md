# SerialCore for Pascal

Use `SerialPortCount()` and zero-based `SerialPort(index)` to enumerate detected ports. `SerialOpen(port, baud)` returns a handle or zero; common constants are `SERIAL_DEFAULT_BAUD` and `SERIAL_FAST_BAUD`. `SerialWrite(handle, text)` sends text. `SerialRead(handle, maximumBytes, timeoutMilliseconds)` reads at most 4095 bytes; zero timeout uses the default set by `SerialTimeout(handle, milliseconds)`. Check `SerialError()` and release the handle with `SerialClose(handle)`. Ports use 8N1.
