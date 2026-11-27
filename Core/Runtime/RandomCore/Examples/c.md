```c
#include <stdio.h>
int main(void) { rb_random_seed(42); printf("%d\n", rb_random_range(1, 6)); return 0; }
```
