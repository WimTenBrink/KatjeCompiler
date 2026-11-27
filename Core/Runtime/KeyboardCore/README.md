# KeyboardCore

KeyboardCore provides SDL key-state queries, an indefinite wait for the next key press, and text-input mode controls. Keyboard events are published using EventCore event codes; the cores communicate through generated-C APIs and have no project dependency on one another.

Supported languages: BASIC, C, and Pascal. SDL keycodes are exposed with the `KEYBOARD_KEY_` prefix.
