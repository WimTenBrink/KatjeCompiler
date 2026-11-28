# KeyboardCore for AWK

`KEYBOARD_READ_CHARACTER()` waits for typed text and returns one UTF-8 character as a string. Letters reflect Shift and the keyboard layout. If an input event contains multiple characters, later calls return the remaining characters. It returns an empty string if the window closes before input. Use it in `print` when you only need text; use another language core for keycodes or held-key state. Keyboard input opens the shared SDL window and requires SDL2 for native builds. The wait has no timeout.
