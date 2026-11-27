# MouseCore

MouseCore adds mouse position, button-state, cursor, and pointer-position helpers for BASIC, C, and Pascal. Coordinates use the configured GraphicsCore origin with positive Y upward. Button-state results are SDL bit masks; `MOUSE_BUTTON_LEFT`, `MOUSE_BUTTON_MIDDLE`, and `MOUSE_BUTTON_RIGHT` are button numbers, not masks.

MouseCore uses EventCore APIs by generated-C symbol without taking a project dependency on EventCore. EventCore initializes the SDL window and exposes mouse-motion, button, and wheel events. Native programs require SDL2.
