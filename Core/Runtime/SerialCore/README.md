# SerialCore

SerialCore detects common Windows COM ports and Linux serial device names, opens ports using 8 data bits, no parity, one stop bit (8N1), and sends/receives UTF-8 text. It supports BASIC, C, and Pascal. Common baud constants are `SERIAL_DEFAULT_BAUD` (9600) and `SERIAL_FAST_BAUD` (115200); Linux accepts only platform baud rates supported by the implementation.

`SerialRead(handle, maximumBytes, timeoutMilliseconds)` is bounded to 4095 bytes. Pass zero to use the timeout configured with `SerialTimeout`; a positive value overrides it for that read. Close every successful port handle. SerialEventCore adds polling callbacks for incoming text on C and Pascal; BASIC serial event bindings are not yet available.
