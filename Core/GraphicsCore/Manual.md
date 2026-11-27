# GraphicsCore Manual

GraphicsCore emits an SDL2-backed C runtime when a program references its graphics functions. Install SDL2 development headers and libraries for the build target and configure the SDL2 include/library directories in **Compiler & Language Settings**. Linux/WSL targets need SDL2 development packages inside the selected WSL distribution. Graphics builds require Clang; the Visual Studio C compiler fallback does not support this runtime. A display server must be available when running the executable. Native bindings are available to BASIC, C, and Pascal; BASIC's legacy graphics statements retain their compatibility framebuffer.

## API

| C API | Behavior |
|---|---|
| `rb_graphics_init(void)` | Opens the initial screen dimensions set in project Build Options; returns nonzero on success. |
| `rb_graphics_mode(int width, int height)` | Creates/resets the screen at the requested dimensions (1..8192 each); returns nonzero on success. Existing graphics resources are replaced. |
| `rb_graphics_clear(uint32_t colorIndex)` | Fills the pixel surface with one 8-bit palette index (0..255). |
| `rb_graphics_set_palette(int index, uint8_t red, uint8_t green, uint8_t blue)` | Sets one of the 256 palette entries. |
| `rb_graphics_pixel(int x, int y, uint32_t colorIndex)` | Sets an in-bounds pixel; `(0,0)` is the bottom-left and positive Y points up. |
| `rb_graphics_line(int x0, int y0, int x1, int y1, uint32_t colorIndex)` | Draws a line in logical bottom-left coordinates. |
| `rb_graphics_draw_bmp(const char *path, int x, int y)` | Loads a BMP with its lower-left corner at `(x,y)` and copies in-bounds pixels; returns nonzero on success. |
| `rb_graphics_present(void)` | Displays the software pixel surface in the SDL window. |
| `rb_graphics_wait(void)` | Processes window-close events until the user closes the window. |
| `rb_graphics_close(void)` | Releases graphics resources and shuts down SDL. |
| `rb_graphics_set_origin(int x, int y)` | Places logical `(0,0)` at screen coordinate `(x,y)` measured from the screen's lower-left; positive X is right and positive Y is up. |
| `rb_graphics_width(void)`, `rb_graphics_height(void)` | Return the active screen dimensions. |
| `rb_graphics_origin_x(void)`, `rb_graphics_origin_y(void)` | Return the configured logical zero point. |
| `rb_graphics_save_png(const char *path)` | Save the framebuffer as an 8-bit indexed PNG; returns nonzero on success. |

Graphics use an 8-bit indexed framebuffer and a 256-entry palette (the default is the classic 16-color set, a 6×6×6 color cube, and 24 grayscale values). Pass palette indices in the range 0..255 to clear, pixel, and line calls; `rb_graphics_set_palette` changes an entry. BMP colors are mapped to their nearest palette color. `rb_graphics_init` opens the configured initial mode once and leaves an already-open screen intact; call `rb_graphics_mode` to explicitly replace it. Call `rb_graphics_present` to show changes, `rb_graphics_save_png` to write the indexed framebuffer, and `rb_graphics_close` when finished.

## Example

```c
int main(void) {
    if (!rb_graphics_init()) return 1;
    rb_graphics_set_palette(16, 16, 24, 32);
    rb_graphics_clear(0);
    rb_graphics_set_origin(0, 0);
    rb_graphics_line(0, 0, 200, 120, 16);
    rb_graphics_present();
    rb_graphics_save_png("screen.png");
    rb_graphics_wait();
    rb_graphics_close();
    return 0;
}
```
