# KeyboardCore for RATFOR

`KEYBOARD_READ_CHARACTER()` waits for typed text and returns one UTF-8 character as a string. Letters reflect Shift and the keyboard layout. If an input event contains multiple characters, later calls return the remaining characters. It returns an empty string if the window closes before input. Use it when you need text; `KEYBOARDWAITKEY`-style keycode access is not exposed in this subset. Keyboard input opens the shared SDL window and requires SDL2 for native builds. The wait has no timeout.
