```c
#include <stdio.h>
int main(void) {
    puts(rb_crypto_sha384_text("hello"));
    puts(rb_crypto_sha512_text("hello"));
    return 0;
}
```
