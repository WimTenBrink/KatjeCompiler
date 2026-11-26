#include <ctype.h>
#include <errno.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <stddef.h>
#include <stdint.h>
static void rb_console_write_text(const char *text) { fputs(text ? text : "", stdout); fflush(stdout); }
static void rb_console_write_number(double value) { printf("%.15g", value); fflush(stdout); }


static void rb_console_newline(void) { fputc(10, stdout); fflush(stdout); }


static int rb_console_read_line(char *buffer, size_t capacity) {
    if (!buffer || capacity < 2 || !fgets(buffer, (int)capacity, stdin)) return 0;
    size_t length = strlen(buffer);
    if (length == capacity - 1 && buffer[length - 1] != 10) {
        int character = getchar();
        if (character != 10 && character != EOF) {
            while (character != 10 && character != EOF) character = getchar();
            buffer[0] = 0;
            return 0;
        }
    }
    while (length && (buffer[length - 1] == 10 || buffer[length - 1] == 13)) buffer[--length] = 0;
    return 1;
}
static int rb_console_read_number(double *value) {
    char buffer[256]; char *end = NULL;
    if (!value || !rb_console_read_line(buffer, sizeof buffer)) return 0;
    errno = 0;
    double parsed = strtod(buffer, &end);
    if (!end || end == buffer || errno == ERANGE) return 0;
    while (*end && isspace((unsigned char)*end)) ++end;
    if (*end) return 0;
    *value = parsed;
    return 1;
}
























































































static void rb_console_write_text(const char *text);
static void rb_console_write_number(double value);
static void rb_console_newline(void);
static int rb_console_read_line(char *buffer, size_t capacity);
static int rb_console_read_number(double *value);

int32_t plm_count;
int32_t plm_index;
int32_t plm_total;
uint8_t plm_values[5];

static void plm_show_total(void);

static void plm_show_total(void)
{
    rb_console_write_text("Total: ");
    rb_console_write_number((double)(plm_total));
    rb_console_newline();
}

int main(void)
{
    { double _plm_input1 = 0.0; if (rb_console_read_number(&_plm_input1)) plm_count = (int32_t)_plm_input1; }
    if (((plm_count > 0) && (plm_count <= 5))) {
        plm_total = (int32_t)(0);
        { int64_t _plm_limit2 = (int64_t)((plm_count - 1)); int64_t _plm_step2 = (int64_t)(1);
            for (plm_index = (int32_t)(0); _plm_step2 != 0 && (_plm_step2 > 0 ? (int64_t)plm_index <= _plm_limit2 : (int64_t)plm_index >= _plm_limit2); plm_index += (int32_t)_plm_step2) {
                plm_values[plm_index] = (uint8_t)((plm_index + 1));
                plm_total = (int32_t)((plm_total + plm_values[(plm_index)]));
            }
        }
        plm_show_total();
    } else {
        rb_console_write_text("Count must be 1..5");
        rb_console_newline();
    }
    return 0;
}
