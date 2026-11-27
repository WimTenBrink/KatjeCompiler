```c
int main(void) {
    if (!rb_event_init()) return 1;
    while (rb_event_wait() != EVENT_SYSTEM_QUIT) {
        printf("mouse=%d,%d buttons=%d\n", rb_mouse_x(), rb_mouse_y(), rb_mouse_buttons());
    }
    rb_event_shutdown();
    return 0;
}
```
