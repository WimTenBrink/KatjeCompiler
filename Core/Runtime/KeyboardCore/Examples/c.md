```c
int main(void) {
    if (!rb_event_init()) return 1;
    int key = rb_keyboard_wait_key();
    printf("key=%d\n", key);
    rb_event_shutdown();
    return 0;
}
```
