# SerialCore

SerialCore discovers common serial ports and exchanges UTF-8 text with devices on Windows and Linux. It opens ports as 8N1 and supports BASIC, C, and Pascal. Baud rates include common platform-supported values; `SERIAL_DEFAULT_BAUD` is 9600 and `SERIAL_FAST_BAUD` is 115200.

Use `SerialPortCount()` and zero-based `SerialPort(index)` to enumerate detected names. Open a port with `SerialOpen(name, baud)`, then use `SerialWrite` and `SerialRead`. The read buffer is capped at 4095 bytes. `SerialTimeout(handle, milliseconds)` sets a default read timeout between 1 and 600000 ms; passing zero as `SerialRead`'s timeout uses that configured default, while a positive timeout overrides it. Call `SerialClose` when finished and inspect `SerialError()` after a failed operation.

Linux port discovery recognizes common `/dev/ttyS*`, `/dev/ttyUSB*`, `/dev/ttyACM*`, `/dev/ttyAMA*`, and `/dev/rfcomm*` devices. Access may require suitable operating-system permissions. Windows discovery checks COM1 through COM256.
