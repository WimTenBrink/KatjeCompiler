# FileCore examples

## c

```c
#include <stdio.h>
int main(void) {
    char line[128];
    if (!rb_file_open(1, "example.txt", "O")) return 1;
    rb_file_write_text(1, "FileCore example");
    rb_file_close(1);
    if (!rb_file_open(1, "example.txt", "I")) return 2;
    if (rb_file_read_line(1, line, sizeof line)) puts(line);
    rb_file_close(1);
    return 0;
}
```

## awk-bounded

```awk
BEGIN { print "Use FileCore's C file API for explicit channel-based file I/O." }
```
