```c
#include <stdint.h>
#include <stdio.h>
int main(void) { int64_t value; char text[32]; if (!rb_integer_parse_i64("42", &value)) return 1; if (!rb_integer_format_i64(value, text, sizeof text)) return 2; puts(text); return 0; }
```
