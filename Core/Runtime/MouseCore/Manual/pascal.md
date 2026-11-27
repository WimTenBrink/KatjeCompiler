# MouseCore for Pascal

`MouseX()`, `MouseY()`, and `MouseButtons()` return the current pointer position and SDL button bit mask. Coordinates use the configured GraphicsCore origin and positive Y points upward. `MouseSetPosition(x,y)` moves the pointer within the focused window; `MouseShowCursor(visible)` controls cursor visibility. Each control function reports success. Use `EVENT_MOUSE_MOVED`, `EVENT_MOUSE_BUTTON_PRESSED`, `EVENT_MOUSE_BUTTON_RELEASED`, and `EVENT_MOUSE_WHEEL` with EventCore handlers.

Button identifiers are `MOUSE_BUTTON_LEFT`, `MOUSE_BUTTON_MIDDLE`, and `MOUSE_BUTTON_RIGHT`; `MouseButtons()` is a bit mask. EventCore opens the SDL window; native builds require SDL2.
