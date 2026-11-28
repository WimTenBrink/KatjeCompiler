# Images for C

`rb_image_draw_bmp(path, x, y)` loads a BMP picture and draws it at bottom-left coordinates in the GraphicsCore window. The picture's colors are converted to the active 256-color palette. `rb_image_save_png(path)` saves the current drawing as an 8-bit PNG image. Initialize GraphicsCore before drawing; both functions return nonzero when successful. Loading supports BMP; saving supports PNG.
