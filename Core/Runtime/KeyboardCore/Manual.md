# KeyboardCore

KeyboardCore adds SDL keyboard helpers for BASIC, C, and Pascal. `KeyboardWaitKey` waits indefinitely for a key-pressed event and returns its SDL keycode; `KeyboardIsDown(keyCode)` checks the current state; start/stop text input toggle SDL text collection. The `KEYBOARD_KEY_*` constants cover common special keys.

KeyboardCore uses EventCore helpers by generated-C symbol without taking a project dependency on EventCore. EventCore initializes the SDL window and dispatches key events. Stop a native process from its terminal to cancel an indefinite wait. Native programs require SDL2.
