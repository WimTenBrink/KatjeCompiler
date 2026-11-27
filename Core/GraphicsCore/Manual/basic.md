# GraphicsCore runtime for BASIC

This reference documents the GraphicsCore runtime as exposed to the BASIC language core ('basic'). Its language-specific names, signatures, generated C mappings, and example are listed below. Runtime helpers are included only when referenced by the program.

GraphicsCore emits an SDL2-backed C runtime when a BASIC program references its graphics functions. Install SDL2 development headers and libraries for the build target and configure the SDL2 include/library directories in **Compiler & Language Settings**. The window is fixed-size. GraphicsCore coordinates start at the lower-left and positive Y points up; `GRAPHICSORIGIN(x,y)` moves the logical zero point. BASIC's legacy drawing statements keep their own compatibility framebuffer.

## API

| C API | Behavior |
|---|---|
| `rb_graphics_init(void)` | Opens the initial screen dimensions set in project Build Options; returns nonzero on success. |
| `rb_graphics_mode(int width, int height)` | Creates/resets the screen at the requested dimensions (1..8192 each); returns nonzero on success. Existing graphics resources are replaced. |
| `rb_graphics_clear(uint32_t colorIndex)` | Fills the pixel surface with one 8-bit palette index (0..255). |
| `rb_graphics_set_palette(int index, uint8_t red, uint8_t green, uint8_t blue)` | Sets one of the 256 palette entries. |
| `rb_graphics_pixel(int x, int y, uint32_t colorIndex)` | Sets an in-bounds pixel to an 8-bit palette index; out-of-bounds coordinates are ignored. |
| `rb_graphics_line(int x0, int y0, int x1, int y1, uint32_t colorIndex)` | Draws a line using an 8-bit palette index. |
| `rb_graphics_draw_bmp(const char *path, int x, int y)` | Loads a BMP file and copies its in-bounds pixels to the surface; returns nonzero on success. |
| `rb_graphics_present(void)` | Displays the software pixel surface in the SDL window. |
| `rb_graphics_wait(void)` | Processes window-close events until the user closes the window. |
| `rb_graphics_close(void)` | Releases graphics resources and shuts down SDL. |

Graphics use an 8-bit indexed framebuffer and a 256-entry palette (the default is the classic 16-color set, a 6×6×6 color cube, and 24 grayscale values). Pass palette indices in the range 0..255 to clear, pixel, and line calls; `rb_graphics_set_palette` changes an entry. BMP colors are mapped to their nearest palette color. Call `rb_graphics_init` or `rb_graphics_mode` before drawing, call `rb_graphics_present` to show changes, and call `rb_graphics_close` when finished.

## Example

```c
int main(void) {
    if (!rb_graphics_init()) return 1;
    rb_graphics_set_palette(16, 16, 24, 32);
    rb_graphics_clear(0);
    rb_graphics_line(0, 0, 200, 120, 16);
    rb_graphics_present();
    rb_graphics_wait();
    rb_graphics_close();
    return 0;
}
```
