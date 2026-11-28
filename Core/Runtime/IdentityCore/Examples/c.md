```c
#include <stdio.h>
int main(void) {
    const char *id = rb_identity_uuid_text();
    if (id[0] == '\0') return 1;
    printf("New identifier: %s\n", id);
    printf("Valid format: %d\n", rb_identity_uuid_valid(id));
    return 0;
}
```
