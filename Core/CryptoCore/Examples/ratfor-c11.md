```ratfor
unsigned char input[] = "hello";
char digest[129];
if (CRYPTO_SHA512(input, 5, digest, sizeof digest)) {
    rb_console_write_text(digest);
    rb_console_newline();
}
```
