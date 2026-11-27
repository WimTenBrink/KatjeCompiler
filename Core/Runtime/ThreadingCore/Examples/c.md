```c
static void calculate(void) {
    int total = 0;
    for (int i = 1; i <= 1000; ++i) total += i;
    rb_thread_post_event(1, total);
}
int worker = rb_thread_start(calculate);
if (worker) {
    rb_thread_join(worker);
    if (rb_thread_poll_event() == 1) printf("Total: %d\n", rb_thread_event_value());
}
```
