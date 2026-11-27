```ratfor
char user[32];
if (JSON_GET_STRING("{\"user\":\"Ada\"}", "user", user, sizeof user)) {
    rb_console_write_text(user);
    rb_console_newline();
}
```
