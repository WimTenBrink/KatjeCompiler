```c
#include <stdio.h>

int main(void) {
    int connection = rb_network_open("127.0.0.1", 9000, NETWORK_TCP);
    if (!connection) {
        fprintf(stderr, "connect error: %d\n", rb_network_last_error());
        return 1;
    }
    rb_network_set_timeout(connection, 2000);
    rb_network_write(connection, "hello from KatjeCompiler\n");
    const char *reply = rb_network_read(connection, 512);
    printf("reply: %s\n", reply);
    rb_network_close(connection);
    return 0;
}
```