```c
#include <stdio.h>
int main(void) {
    char value[64];
    if (!rb_json_get_string("{\"user\":\"Ada\"}", "user", value, sizeof value)) return 1;
    puts(value);
    return 0;
}
```
