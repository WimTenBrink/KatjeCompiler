```c
#include <stdio.h>
int main(void) {
    char stamp[64];
    if (!rb_datetime_format(rb_datetime_now(), "%Y-%m-%d %H:%M:%S", stamp, sizeof stamp, 0)) return 1;
    puts(stamp);
    return 0;
}
```
