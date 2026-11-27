```ratfor
unsigned char input[] = "hello";
char digest[65];
if (CRYPTO_SHA256(input, 5, digest, sizeof digest)) {
    rb_console_write_text(digest);
    rb_console_newline();
}
```
