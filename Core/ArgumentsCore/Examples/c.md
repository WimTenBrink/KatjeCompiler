```c
#include <stdio.h>
int main(void) {
    int count = rb_args_count();
    printf("Argument count: %d\n", count);
    if (count > 0) puts(rb_args_get(0));
    return 0;
}
```
