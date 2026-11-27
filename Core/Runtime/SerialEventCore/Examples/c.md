```c
int port = rb_serial_open("/dev/ttyACM0", SERIAL_FAST_BAUD);
if (!port) return 1;
rb_serial_event_bind(on_serial_data);
rb_serial_event_poll(port, 1000);
rb_serial_event_unbind();
rb_serial_close(port);
```
