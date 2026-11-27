# MouseCore for C

`rb_mouse_x()`, `rb_mouse_y()`, and `rb_mouse_buttons()` return the current pointer position and SDL button bit mask. Coordinates are relative to the focused graphics window and use bottom-left origin, like GraphicsCore. `rb_mouse_set_position(x,y)` moves the pointer within the focused window; `rb_mouse_show_cursor(visible)` controls cursor visibility. Button constants use the `MOUSE_BUTTON_` prefix. Native builds require SDL2.
