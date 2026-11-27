```c
#include <stdio.h>

int main(void) {
    const char *root = rb_disk_root_at(0);
    int search = rb_disk_find_first(root, "*.*", DISK_ATTRIBUTE_DIRECTORY);
    if (!search) return 1;
    do {
        printf("%s attributes=%d size=%.0f\n", rb_disk_find_name(search),
               rb_disk_find_attributes(search), rb_disk_find_size(search));
    } while (rb_disk_find_next(search));
    rb_disk_find_close(search);
    return 0;
}
```