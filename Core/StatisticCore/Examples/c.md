```c
#include <stdio.h>

int main(void)
{
    int data = rb_stat_data_create();
    if (data == 0) {
        fputs("Could not create dataset.\n", stderr);
        return 1;
    }

    if (!rb_stat_data_add(data, 2.0) ||
        !rb_stat_data_add(data, 4.0) ||
        !rb_stat_data_add(data, 8.0)) {
        rb_stat_data_destroy(data);
        fputs("Could not add dataset values.\n", stderr);
        return 1;
    }

    printf("Mean: %.2f\n", rb_stat_mean(data));
    printf("Median: %.2f\n", rb_stat_median(data));
    rb_stat_data_destroy(data);
    return 0;
}
```
