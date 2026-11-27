# KeyboardCore for C

`rb_keyboard_wait_key()` waits indefinitely for a key press and returns its SDL keycode. `rb_keyboard_is_down(keyCode)` checks current key state. `rb_keyboard_start_text_input()` and `rb_keyboard_stop_text_input()` toggle SDL text input; events are dispatched through EventCore. Common key constants use the `KEYBOARD_KEY_` prefix. Native builds require SDL2; waits have no built-in timeout.
