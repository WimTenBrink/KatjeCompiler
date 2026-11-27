```c
int main(void) {
    int items = rb_handle_create(RB_HANDLE_STRING_INTEGER);
    if (!items || !rb_handle_set_si(items, "apples", 12)) return 1;
    if (!rb_handle_has_string(items, "apples") || rb_handle_get_si(items, "apples") != 12) return 2;
    if (!rb_handle_set_si(items, "apples", 15) || rb_handle_count(items) != 1) return 3;
    if (!rb_handle_delete_string(items, "apples") || !rb_handle_destroy(items)) return 4;
    return 0;
}
```
