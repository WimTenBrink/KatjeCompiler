# MouseCore for BASIC

`MOUSEX()`, `MOUSEY()`, and `MOUSEBUTTONS()` return the current pointer position and SDL button bit mask. Coordinates use the configured GraphicsCore origin and positive Y points upward. `MOUSESETPOSITION(x,y)` moves the pointer within the focused window; `MOUSESHOWCURSOR(visible)` controls cursor visibility. Each control function reports success. Use `EVENT_MOUSE_MOVED`, `EVENT_MOUSE_BUTTON_PRESSED`, `EVENT_MOUSE_BUTTON_RELEASED`, and `EVENT_MOUSE_WHEEL` with EventCore handlers.

Button identifiers are `MOUSE_BUTTON_LEFT`, `MOUSE_BUTTON_MIDDLE`, and `MOUSE_BUTTON_RIGHT`; `MOUSEBUTTONS()` is a bit mask, so test a button with `MOUSEBUTTONS() AND 2^(MOUSE_BUTTON_LEFT-1)`. EventCore opens the SDL window; native builds require SDL2.
