```ratfor
int value;
if (PARSE_BOOLEAN("true", &value)) {
    rb_console_write_text(BOOLEAN_TEXT(value));
    rb_console_newline();
}
```
