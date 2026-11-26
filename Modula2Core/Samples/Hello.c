#include <ctype.h>
#include <errno.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <math.h>
#include <stddef.h>
#include <stdint.h>
static void rb_console_write_text(const char *text) { fputs(text ? text : "", stdout); fflush(stdout); }

static void rb_console_write_integer(int value, int width) { if (width > 0) printf("%*d", width, value); else printf("%d", value); fflush(stdout); }
static void rb_console_write_real(double value, int precision) { int digits = precision < 1 ? 17 : precision > 17 ? 17 : precision; printf("%.*g", digits, value); fflush(stdout); }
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
















static double rb_math_sqrt(double x) { return sqrt(x); }







































































static void rb_console_write_text(const char *text);
static void rb_console_write_number(double value);
static void rb_console_write_integer(int value, int width);
static void rb_console_write_real(double value, int precision);
static void rb_console_newline(void);
static int rb_console_read_line(char *buffer, size_t capacity);
static int rb_console_read_number(double *value);

typedef int32_t m2_small;
typedef int32_t m2_vector[3];
typedef struct m2_pair { int32_t m2_left; int32_t m2_right; } m2_pair;
typedef enum { m2_shade_red, m2_shade_green, m2_shade_blue } m2_shade;

#define m2_limit (3)

int32_t m2_index;
int32_t m2_input;
int32_t m2_score;
double m2_result;
m2_pair m2_item;
m2_vector m2_values;
m2_shade m2_color;

static void m2_report(void);

static void m2_report(void)
{
    rb_console_write_text("Sum: ");
    rb_console_write_integer((int)(m2_score), (int)(0));
    rb_console_newline();
}

int main(void)
{
    rb_console_write_text("Enter an integer: ");
    { double _m2_input1 = 0.0; if (rb_console_read_number(&_m2_input1) ) m2_input = (int32_t)_m2_input1; }
    rb_console_write_text("You entered: ");
    rb_console_write_integer((int)(m2_input), (int)(0));
    rb_console_newline();
    m2_score = 0;
    m2_values[(0)] = 3;
    m2_values[(1)] = 4;
    m2_values[(2)] = 5;
    m2_item.m2_left = m2_values[(0)];
    m2_item.m2_right = m2_values[(1)];
    m2_score = (m2_score + m2_values[(2)]);
    m2_color = m2_shade_green;
    { int64_t _m2_limit2 = (int64_t)(m2_limit); int64_t _m2_step2 = (int64_t)(1);
        for (m2_index = (int32_t)(1); _m2_step2 != 0 && (_m2_step2 > 0 ? (int64_t)m2_index <= _m2_limit2 : (int64_t)m2_index >= _m2_limit2); m2_index += (int32_t)_m2_step2) {
            m2_score = (m2_score + m2_index);
        }
    }
    if ((m2_score > 0)) {
        m2_report();
    } else if ((m2_score == 0)) {
        rb_console_write_text("Zero");
        rb_console_newline();
    } else {
        rb_console_write_text("Negative");
        rb_console_newline();
    }
    switch (m2_color) {
    case m2_shade_red:
            rb_console_write_text("red");
        break;
    case m2_shade_green:
            rb_console_write_text("green");
        break;
    case m2_shade_blue:
            rb_console_write_text("blue");
        break;
    default:
            rb_console_write_text("unknown");
        break;
    }
    rb_console_newline();
    m2_result = rb_math_sqrt(((m2_item.m2_left * m2_item.m2_left) + (m2_item.m2_right * m2_item.m2_right)));
    rb_console_write_text("Result: ");
    rb_console_write_real((double)(m2_result), (int)(2));
    rb_console_newline();
    return 0;
}
