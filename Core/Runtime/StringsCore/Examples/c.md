```c
#include <stdio.h>
int main(void) { printf("%zu bytes; valid UTF-8: %d\n", rb_string_length("hello"), rb_string_utf8_valid("hello")); return 0; }
```
