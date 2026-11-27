# ThreadingCore for C

Start a parameterless worker with `rb_thread_start(worker_function)`, check it with `rb_thread_is_running(handle)`, and release it by waiting in `rb_thread_join(handle)`. Pin it to an online logical CPU with `rb_thread_set_affinity(handle, zero_based_cpu_index)`; query CPU count with `rb_thread_cpu_count()`.

Workers communicate with the main thread through `rb_thread_post_event(code, value)`. The main thread drains the bounded 256-event queue with `rb_thread_poll_event()` and reads `rb_thread_event_code()` / `rb_thread_event_value()`. Posting fails when the queue is full. Avoid mutable global state in workers; C cannot enforce this restriction.

This core creates threads, not separate processes. Event payloads are integer pairs.
