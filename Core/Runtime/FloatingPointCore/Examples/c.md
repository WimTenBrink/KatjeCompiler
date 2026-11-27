```c
#include <stdio.h>
int main(void) { double value; char text[32]; if (!rb_float_parse("3.14159", &value)) return 1; if (!rb_float_format(value, 6, text, sizeof text)) return 2; puts(text); return 0; }
```
