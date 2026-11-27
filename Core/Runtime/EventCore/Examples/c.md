```c
static void on_key(void) { printf("key=%d\n", rb_event_current_key()); }
static void on_quit(void) { puts("quit requested"); }
int main(void) {
    if (!rb_event_init()) return 1;
    rb_event_bind(EVENT_KEY_PRESSED, on_key);
    rb_event_bind(EVENT_SYSTEM_QUIT, on_quit);
    while (rb_event_wait() != EVENT_SYSTEM_QUIT) { }
    rb_event_shutdown();
    return 0;
}
```
