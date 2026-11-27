# CsvCore examples

## c

```c
#include <stdio.h>
int main(void) {
    char row[] = "Ada,42";
    char *fields[2];
    int count = rb_csv_parse(row, ',', fields, 2);
    if (count != 2) return 1;
    rb_csv_write_field(fields[0], ',');
    rb_csv_write_delimiter(',');
    rb_csv_write_field(fields[1], ',');
    rb_csv_write_newline();
    return 0;
}
```
