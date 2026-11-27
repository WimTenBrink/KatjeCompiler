# NetworkEventCore for C

Call `rb_network_listen(port)`, pass its result to `rb_network_event_watch(listener)`, bind callbacks with `rb_network_event_bind(event_code, callback)`, and poll with `rb_network_event_poll(timeout_ms)`. The poll returns one event code or zero; callbacks run synchronously on the polling thread. Read the current client and text with `rb_network_event_current_client()` and `rb_network_event_current_text()`. Close listener/client handles with `rb_network_close`.

TCP is a byte stream; received chunks are limited to 4095 bytes and do not imply message boundaries. TCP is unencrypted.
