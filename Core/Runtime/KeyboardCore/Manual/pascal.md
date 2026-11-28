# KeyboardCore for Pascal

`KeyboardReadCharacter()` waits for typed text and returns one UTF-8 character as a string, so letters include the effects of Shift and keyboard layout. If one input event contains multiple characters, later calls return the remaining characters. It returns an empty string if the window closes before a character arrives. `KeyboardWaitKey()` instead returns a keycode, useful for arrows and other non-text keys. `KeyboardIsDown(keyCode)` checks current key state. `KeyboardStartTextInput()` and `KeyboardStopTextInput()` toggle text input. These calls use the EventCore window; waits have no timeout, so use the terminal Stop button to cancel the program.

Common `KEYBOARD_KEY_` constants are `BACKSPACE`, `TAB`, `ENTER`, `ESCAPE`, `SPACE`, `LEFT`, `RIGHT`, `UP`, and `DOWN`. Bind `EVENT_KEY_PRESSED` to a parameterless Pascal procedure to process keys asynchronously. This runtime uses the EventCore SDL window and requires SDL2 for native builds.
