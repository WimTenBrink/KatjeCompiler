```c
#include <stdio.h>

int main(void) {
    if (rb_serial_port_count() == 0) {
        puts("No serial ports detected");
        return 0;
    }
    int connection = rb_serial_open(rb_serial_port_name(0), SERIAL_DEFAULT_BAUD);
    if (!connection) {
        fprintf(stderr, "serial open error: %d\n", rb_serial_last_error());
        return 1;
    }
    rb_serial_set_timeout(connection, 1000);
    rb_serial_write(connection, "status?\n");
    printf("Reply: %s\n", rb_serial_read(connection, 256, 0));
    rb_serial_close(connection);
    return 0;
}
```