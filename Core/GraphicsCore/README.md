# GraphicsCore

GraphicsCore emits an SDL2-backed C runtime for an 8-bit indexed software framebuffer with a 256-color palette, configurable screen modes, pixel/line/BMP drawing, 8-bit PNG output, and event handling. Its stable runtime ID is `graphics`; it has no other KatjeCompiler Core dependency and provides BASIC, C, and Pascal bindings.

The configured width and height are the initial mode dimensions. Users cannot resize the SDL window; programs may explicitly replace the screen mode with `rb_graphics_mode(width, height)`. Logical coordinates start at the bottom-left with positive X right and positive Y up. `rb_graphics_set_origin(x, y)` moves logical (0,0) to a different bottom-left-based screen location. Pixel and drawing colors are palette indices. See [Manual.md](Manual.md) for APIs and build prerequisites.
