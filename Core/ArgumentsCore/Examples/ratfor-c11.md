```ratfor
int count;
count = ARG_COUNT();
rb_console_write_integer(count, 0);
rb_console_newline();
if (count > 0) {
    rb_console_write_text(ARG(0));
    rb_console_newline();
}
```
