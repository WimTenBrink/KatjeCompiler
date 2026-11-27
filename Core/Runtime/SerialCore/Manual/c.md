# SerialCore for C

Use `rb_serial_port_count()` and zero-based `rb_serial_port_name(index)` to enumerate detected ports. `rb_serial_open(port, baud)` returns a handle or zero; common constants are `SERIAL_DEFAULT_BAUD` and `SERIAL_FAST_BAUD`. `rb_serial_write(handle, text)` sends text. `rb_serial_read(handle, maximumBytes, timeoutMilliseconds)` reads at most 4095 bytes; zero timeout uses the default set by `rb_serial_set_timeout(handle, milliseconds)`. Check `rb_serial_last_error()` and release the handle with `rb_serial_close(handle)`. Ports use 8N1.
