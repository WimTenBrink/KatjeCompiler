# GraphicsCore examples

## basic

```basic
SCREEN 1
CLS
LINE (0, 0)-(200, 120), 15
```

## c

```c
int main(void) {
    if (!rb_graphics_init()) return 1;
    rb_graphics_clear(0);
    rb_graphics_line(0, 0, 200, 120, 15);
    rb_graphics_present();
    rb_graphics_wait();
    rb_graphics_close();
    return 0;
}
```
