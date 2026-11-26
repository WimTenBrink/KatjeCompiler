# GraphicsCore

GraphicsCore emits an SDL2-backed C runtime for window creation and an 8-bit indexed software framebuffer, including a 256-color palette, screen modes, clear, pixel, line, BMP image, present, event-wait, and cleanup operations. Its stable runtime ID is `graphics`; it has no other KatjeCompiler Core dependency but requires SDL2 development headers and libraries for the selected target.

The configured Setup width and height are the initial mode dimensions. A generated program calls `rb_graphics_init()` to open that mode, or `rb_graphics_mode(width, height)` to create a different one. Pixel and drawing colors are palette indices; the default palette includes classic colors, a color cube, and grayscale entries, and can be customized. See [Manual.md](Manual.md) for APIs and build prerequisites.
