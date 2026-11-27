# EventCore for C

EventCore receives SDL window/system, keyboard, and mouse events on Windows and Linux. `rb_event_init()` opens the fixed-size graphics window. Register parameterless callbacks with `rb_event_bind(EVENT_CODE, callback)`, remove all callbacks for a code with `rb_event_unbind(EVENT_CODE)`, and process events with `rb_event_poll()` or the indefinite `rb_event_wait()`. Poll/wait return the event code or zero. `rb_event_shutdown()` closes the window.

`rb_event_current_code`, `rb_event_current_key`, `rb_event_current_modifiers`, `rb_event_current_mouse_x`, `rb_event_current_mouse_y`, `rb_event_current_mouse_buttons`, `rb_event_current_text`, and `rb_event_quit_requested` expose current event state. Event codes use the `EVENT_` prefix and cover system, keyboard, and mouse events. Native builds require SDL2. Wait calls have no built-in timeout.
