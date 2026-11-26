#include <stdio.h>
#include <string.h>
#include <stddef.h>
#include <stdlib.h>
static void rb_console_write_text(const char *text) { fputs(text ? text : "", stdout); fflush(stdout); }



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


static FILE *rb_file_handles[32];


static int rb_file_close(int channel) {
    if (channel < 0 || channel >= 32 || !rb_file_handles[channel]) return 0;
    int result = fclose(rb_file_handles[channel]); rb_file_handles[channel] = NULL; return result == 0;
}
static int rb_file_read_line(int channel, char *buffer, size_t capacity) {
    if (channel < 0 || channel >= 32 || !rb_file_handles[channel] || !buffer || capacity == 0 || !fgets(buffer, (int)capacity, rb_file_handles[channel])) return 0;
    size_t length = strlen(buffer);
    while (length && (buffer[length - 1] == 10 || buffer[length - 1] == 13)) buffer[--length] = 0;
    return 1;
}



















































































static int __sql_split(char *s, char **fields, int capacity, char delimiter)
{
    if (!s || !fields || capacity <= 0) return -1;
    int count = 1;
    int quoted = 0;
    fields[0] = s;
    char *write = s;
    for (char *read = s; ; ++read)
    {
        char value = *read;
        if (value == '\"')
        {
            if (quoted && read[1] == '\"') { *write++ = '\"'; ++read; }
            else quoted = !quoted;
            continue;
        }
        if (value == '\0') { *write = '\0'; return quoted ? -1 : count; }
        if (!quoted && (value == delimiter || value == '\r' || value == '\n'))
        {
            if (value == delimiter)
            {
                if (count >= capacity) return -1;
                *write++ = '\0';
                fields[count++] = write;
                continue;
            }
            *write = '\0';
            return quoted ? -1 : count;
        }
        *write++ = value;
    }
}
static void __sql_csv(const char *text)
{
    rb_console_write_text("\"");
    while (text && *text != '\0')
    {
        if (*text == '\"') rb_console_write_text("\"");
        char character[2] = {*text++, '\0'};
        rb_console_write_text(character);
    }
    rb_console_write_text("\"");
}
struct __sql_input_0
{
    char __field_0[256];
    char __field_1[256];
    long long __field_2;
    double __field_3;
};
struct __sql_result_0 { char value[2][256]; double number[2]; };
static int __sql_compare_0(const void *left, const void *right)
{
    const struct __sql_result_0 *first = (const struct __sql_result_0 *)left;
    const struct __sql_result_0 *second = (const struct __sql_result_0 *)right;
    if (first->number[1] > second->number[1]) return -1;
    if (first->number[1] < second->number[1]) return 1;
    return 0;
}

int main(void)
{
    double __v_threshold = (double)(0.0);
    (void)__v_threshold;
    __v_threshold = (double)(100);
    if (__v_threshold>0)
    {
    rb_console_write_text("Sales summary");
    rb_console_newline();
    }
    else
    {
    rb_console_write_text("No sales");
    rb_console_newline();
    }
    {
        int __owns_input_0 = 0;
        char __line_0[8192];
        char *__fields_0[4];
        int __header_0 = 1;
        struct __sql_result_0 *__rows_0 = (struct __sql_result_0 *)calloc(4096u, sizeof * __rows_0);
        if (__rows_0 == NULL) { if (__owns_input_0) (void)rb_file_close(0); return 3; }
        size_t __row_count_0 = 0;
        struct __sql_group_0 { char key[1][256]; double value[1]; double count[1]; int initialized[1]; };
        struct __sql_group_0 *__groups_0 = (struct __sql_group_0 *)calloc(4096u, sizeof * __groups_0);
        if (__groups_0 == NULL) { free(__rows_0); if (__owns_input_0) (void)rb_file_close(0); return 3; }
        size_t __group_count_0 = 0u;
        while ((__owns_input_0 ? rb_file_read_line(0, __line_0, sizeof __line_0) : rb_console_read_line(__line_0, sizeof __line_0)) != 0)
        {
            if (__header_0) { __header_0 = 0; continue; }
            int __field_count_0 = __sql_split(__line_0, __fields_0, 4, ',');
            if (__field_count_0 != 4) continue;
            struct __sql_input_0 __input_0 = {0};
            (void)snprintf(__input_0.__field_0, sizeof __input_0.__field_0, "%s", __fields_0[0]);
            (void)snprintf(__input_0.__field_1, sizeof __input_0.__field_1, "%s", __fields_0[1]);
            __input_0.__field_2 = strtoll(__fields_0[2], NULL, 10);
            __input_0.__field_3 = strtod(__fields_0[3], NULL);
            (void)__input_0;
            if (!(__input_0.__field_2>0)) continue;
            size_t __g_0 = 0u;
            for (; __g_0 < __group_count_0; ++__g_0)
            {
                if (strcmp(__groups_0[__g_0].key[0], __input_0.__field_0) == 0) break;
            }
            if (__g_0 == __group_count_0)
            {
                if (__group_count_0 >= 4096u) { free(__groups_0); free(__rows_0); if (__owns_input_0) (void)rb_file_close(0); return 4; }
                (void)snprintf(__groups_0[__g_0].key[0], 256, "%s", __input_0.__field_0);
                ++__group_count_0;
            }
            __groups_0[__g_0].value[0] += (double)((double)__input_0.__field_3);
            __groups_0[__g_0].count[0] += 1.0;
        }
        if (__owns_input_0) (void)rb_file_close(0);
        for (size_t __g_0 = 0; __g_0 < __group_count_0; ++__g_0)
        {
            if (__row_count_0 >= 4096u) { free(__groups_0); free(__rows_0); return 4; }
            double __agg_0_0 = __groups_0[__g_0].value[0];
            if (!(__agg_0_0>__v_threshold)) continue;
            size_t __r_0 = __row_count_0;
            (void)snprintf(__rows_0[__r_0].value[0], 256, "%s", __groups_0[__g_0].key[0]);
            __rows_0[__r_0].number[1] = __agg_0_0;
            (void)snprintf(__rows_0[__r_0].value[1], 256, "%.15g", __agg_0_0);
            ++__row_count_0;
        }
        qsort(__rows_0, __row_count_0, sizeof *__rows_0, __sql_compare_0);
        __sql_csv("region");
        rb_console_write_text(",");
        __sql_csv("revenue_total");
        rb_console_newline();
        size_t __print_count_0 = __row_count_0;
        if (__print_count_0 > 10u) __print_count_0 = 10u;
        for (size_t __i_0 = 0; __i_0 < __print_count_0; ++__i_0)
        {
            size_t __r_0 = __i_0;
        __sql_csv(__rows_0[__r_0].value[0]);
            rb_console_write_text(",");
        __sql_csv(__rows_0[__r_0].value[1]);
            rb_console_newline();
        }
        free(__rows_0);
        free(__groups_0);
    }
    return 0;
}
