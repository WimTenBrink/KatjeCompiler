```c
#include <stdio.h>
int main(void) {
    int items = rb_collection_array_create(4);
    if (!items) return 1;
    rb_collection_array_set(items, 0, 12.0);
    rb_collection_array_set(items, 1, 25.0);
    printf("Second array item: %.0f\n", rb_collection_array_get(items, 1));

    int list = rb_collection_list_create(8);
    if (!list) return 1;
    rb_collection_list_append(list, 12.0);
    rb_collection_list_append(list, 25.0);
    printf("Second item: %.0f\n", rb_collection_list_get(list, 1));

    int map = rb_collection_map_create(2);
    if (!map) return 2;
    rb_collection_map_set_si(map, "apples", 4);
    printf("Apples: %d\n", rb_collection_map_get_si(map, "apples"));
    rb_collection_map_destroy(map);
    rb_collection_list_destroy(list);
    rb_collection_array_destroy(items);
    return 0;
}
```
