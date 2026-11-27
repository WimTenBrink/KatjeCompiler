```ratfor
int64_t value;
char text[32];
if (PARSE_INT64("42", &value) && FORMAT_INT64(value, text, sizeof text)) {
    rb_console_write_text(text);
    rb_console_newline();
}
```
