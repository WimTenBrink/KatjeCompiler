```c
#include <stdio.h>
int main(void) {
    if (!rb_graphics_init()) return 1;
    if (!rb_image_draw_bmp("sample.bmp", 20, 20)) {
        rb_graphics_close();
        return 2;
    }
    if (!rb_image_save_png("picture.png")) {
        rb_graphics_close();
        return 3;
    }
    rb_graphics_close();
    puts("Saved picture.png");
    return 0;
}
```
