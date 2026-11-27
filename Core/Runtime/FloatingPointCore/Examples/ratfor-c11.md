```ratfor
double value;
char text[32];
if (PARSE_REAL("3.14159", &value) && FORMAT_REAL(value, 6, text, sizeof text)) {
    rb_console_write_text(text);
    rb_console_newline();
}
```
