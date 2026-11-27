# KeyboardCore for Pascal

`KeyboardWaitKey()` waits indefinitely for a key press and returns its SDL keycode. `KeyboardIsDown(keyCode)` checks current key state. `KeyboardStartTextInput()` and `KeyboardStopTextInput()` toggle SDL text input; text and key events are dispatched through EventCore. The wait has no built-in timeout; use the terminal Stop button to cancel the running program.

Common `KEYBOARD_KEY_` constants are `BACKSPACE`, `TAB`, `ENTER`, `ESCAPE`, `SPACE`, `LEFT`, `RIGHT`, `UP`, and `DOWN`. Bind `EVENT_KEY_PRESSED` to a parameterless Pascal procedure to process keys asynchronously. This runtime uses the EventCore SDL window and requires SDL2 for native builds.
