```c
int listener = rb_network_listen(9000);
if (!listener || !rb_network_event_watch(listener)) return 1;
while (rb_network_event_poll(1000)) {
    if (rb_network_event_current_code() == NETWORK_EVENT_DATA)
        printf("client %d: %s\n", rb_network_event_current_client(), rb_network_event_current_text());
}
rb_network_close(listener);
```
