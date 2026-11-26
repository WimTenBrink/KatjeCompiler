#include <stdio.h>
#include <string.h>
#include <stddef.h>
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


























































































static void rb_console_write_text(const char *text);
static void rb_console_write_number(double value);
static void rb_console_newline(void);
static int rb_console_read_line(char *buffer, size_t capacity);

static double js_fn_addBonus(double js_value);

static double js_fn_addBonus(double js_value)
{
    (void)js_value;
    return (double)(js_value+1);
}

int main(void)
{
    (void)js_fn_addBonus;
    const char * const js_prompt = "Enter your name: ";
    (void)js_prompt;
    rb_console_write_text(js_prompt);
    rb_console_newline();
    char js_name_buffer[1024]; 
    const char * js_name = js_name_buffer;
    if (!rb_console_read_line(js_name_buffer, sizeof js_name_buffer)) js_name_buffer[0] = '\0';
    (void)js_name;
    const double js_scores[3] = { 2, 3, 4 };
    (void)js_scores;
    double js_total = 0;
    (void)js_total;
    for (double js_index = 0; js_index<3; js_index++)
    {
        js_total += js_scores[(int)(js_index)];
    }
    double js_retries = 0;
    (void)js_retries;
    while (js_retries<1)
    {
        js_retries++;
    }
    double js_adjusted = js_fn_addBonus(js_total);
    (void)js_adjusted;
    int js_isPassing = js_adjusted>=10;
    (void)js_isPassing;
    if (js_isPassing)
    {
        rb_console_write_text("Hello");
        rb_console_write_text(" ");
        rb_console_write_text(js_name);
        rb_console_write_text(" ");
        rb_console_write_text("your score is");
        rb_console_write_text(" ");
        rb_console_write_number((double)(js_adjusted)); 
        rb_console_newline();
    }
    else
    {
        rb_console_write_text("Hello");
        rb_console_write_text(" ");
        rb_console_write_text(js_name);
        rb_console_write_text(" ");
        rb_console_write_text("your score is");
        rb_console_write_text(" ");
        rb_console_write_number((double)(js_adjusted)); 
        rb_console_newline();
    }
    rb_console_write_text("Passing:");
    rb_console_write_text(" ");
    if (js_isPassing) rb_console_write_text("true"); else rb_console_write_text("false");
    rb_console_newline();
    {
        double js_switch_value_0 = (double)(js_total);
        int js_switch_case_1 = -1;
        if (js_switch_case_1 < 0 && js_switch_value_0 == (double)(9)) js_switch_case_1 = 0;
        if (js_switch_case_1 < 0) js_switch_case_1 = 1;
        switch (js_switch_case_1)
        {
            case 0:
            {
                rb_console_write_text("All scores added correctly.");
                rb_console_newline();
                break;
            }
            case 1:
            {
                rb_console_write_text("Unexpected total:");
                rb_console_write_text(" ");
                rb_console_write_number((double)(js_total)); 
                rb_console_newline();
                break;
            }
            case -1:
            break;
            default:
            break;
        }
    }
    return 0;
}
