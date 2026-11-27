```ratfor
double now;
char stamp[64];
now = DATETIME_NOW();
if (DATETIME_FORMAT(now, "%Y-%m-%d %H:%M:%S", stamp, sizeof stamp, 0)) {
    rb_console_write_text(stamp);
    rb_console_newline();
}
```
