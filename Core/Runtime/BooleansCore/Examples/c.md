```c
#include <stdio.h>
int main(void) { int value = 0; if (!rb_boolean_parse("true", &value)) return 1; puts(rb_boolean_format(value)); return 0; }
```
