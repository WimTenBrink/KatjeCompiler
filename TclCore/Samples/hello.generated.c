#include <stdio.h>
#include <string.h>
#include <stddef.h>
#include <errno.h>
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


























































































static void rb_console_write_text(const char *text);
static void rb_console_newline(void);
static int rb_console_read_line(char *buffer, size_t capacity);

#define TCL_STACK_CAPACITY 256
#define TCL_ARENA_CAPACITY 65536
#define TCL_INPUT_CAPACITY 4096
#define TCL_VARIABLE_COUNT 5
static const char *tcl_frames[TCL_STACK_CAPACITY][TCL_VARIABLE_COUNT];
static size_t tcl_frame_depth;
static char tcl_arena[TCL_ARENA_CAPACITY];
static size_t tcl_arena_used;
static void tcl_fail(const char *message) { rb_console_write_text(message); rb_console_newline(); exit(2); }
static const char *tcl_store(const char *value) {
    if (!value) value = "";
    size_t length = strlen(value) + 1;
    if (length > TCL_ARENA_CAPACITY - tcl_arena_used) tcl_fail("Tcl string arena exhausted");
    char *stored = tcl_arena + tcl_arena_used; memcpy(stored, value, length); tcl_arena_used += length; return stored;
}
static int tcl_frame_push(void) {
    if (tcl_frame_depth == TCL_STACK_CAPACITY) { tcl_fail("Tcl procedure stack limit exceeded"); return 0; }
    for (size_t i = 0; i < TCL_VARIABLE_COUNT; ++i) tcl_frames[tcl_frame_depth][i] = "";
    ++tcl_frame_depth; return 1;
}
static void tcl_frame_pop(void) { if (tcl_frame_depth) --tcl_frame_depth; }
static const char *tcl_frame_get(size_t slot) { return tcl_frame_depth && slot < TCL_VARIABLE_COUNT ? tcl_frames[tcl_frame_depth - 1][slot] : ""; }
static void tcl_frame_set(size_t slot, const char *value) { if (!tcl_frame_depth || slot >= TCL_VARIABLE_COUNT) tcl_fail("Invalid Tcl variable slot"); tcl_frames[tcl_frame_depth - 1][slot] = tcl_store(value); }
static const char *tcl_number(double value) { char buffer[64]; (void)snprintf(buffer, sizeof buffer, "%.15g", value); return tcl_store(buffer); }
static double tcl_numeric(const char *value) { char *end = NULL; errno = 0; double number = strtod(value ? value : "", &end); return end == (value ? value : "") || errno == ERANGE ? 0.0 : number; }





static const char *tcl_read_string(void) { char buffer[TCL_INPUT_CAPACITY]; if (!rb_console_read_line(buffer, sizeof buffer)) return NULL; return tcl_store(buffer); }

static const char *tcl_proc_sumTo(const char *tcl_arg_0);

static const char *tcl_proc_sumTo(const char *tcl_arg_0)
{
    if (!tcl_frame_push()) return "";
    tcl_frame_set(0, tcl_arg_0);
    const char *tcl_return_value = "";
    tcl_frame_set(2, "0");
    tcl_frame_set(1, "1");
    while (tcl_numeric(tcl_frame_get(1)) <= tcl_numeric(tcl_frame_get(0)))
    {
        tcl_frame_set(2, tcl_number((double)(tcl_numeric(tcl_frame_get(2)) + tcl_numeric(tcl_frame_get(1)))));
        tcl_frame_set(1, tcl_number((double)(tcl_numeric(tcl_frame_get(1)) + 1)));
    }
    tcl_return_value = tcl_frame_get(2);
    goto tcl_proc_done;
tcl_proc_done:
    tcl_frame_pop();
    return tcl_return_value;
}

int main(void)
{
    if (!tcl_frame_push()) return 2;
    rb_console_write_text("Enter a limit: ");
    { const char *tcl_line = tcl_read_string();
        tcl_frame_set(0, tcl_line ? tcl_line : "");
    }
    tcl_frame_set(3, tcl_proc_sumTo(tcl_frame_get(0)));
    if (tcl_numeric(tcl_frame_get(3)) == 15)
    {
        rb_console_write_text("Sum is 15");
        rb_console_newline();
    }
    else if (tcl_numeric(tcl_frame_get(3)) == 0)
    {
        rb_console_write_text("The input was not a positive limit");
        rb_console_newline();
    }
    else
    {
        rb_console_write_text("Sum:");
        rb_console_newline();
        rb_console_write_text(tcl_frame_get(3));
        rb_console_newline();
    }
    tcl_frame_set(1, "0");
    while (1)
    {
        if (!( tcl_numeric(tcl_frame_get(1)) < 2)) break;
        rb_console_write_text(tcl_number((double)strlen(tcl_frame_get(3))));
        rb_console_newline();
        tcl_frame_set(1, tcl_number((double)(tcl_numeric(tcl_frame_get(1)) + 1)));
    }
    { static const char *const tcl_foreach_values_824297bb13a842efb48eaf0d0b3736f4[] = {"Tcl", "procedural", "sample"};
        for (size_t tcl_foreach_index_cfcf1b3aaa17401da86c6dae83633432 = 0; tcl_foreach_index_cfcf1b3aaa17401da86c6dae83633432 < 3; ++tcl_foreach_index_cfcf1b3aaa17401da86c6dae83633432)
        {
            tcl_frame_set(4, tcl_foreach_values_824297bb13a842efb48eaf0d0b3736f4[tcl_foreach_index_cfcf1b3aaa17401da86c6dae83633432]); 
            rb_console_write_text(tcl_frame_get(4));
            rb_console_newline();
        }
    }
    tcl_frame_pop();
    return 0;
}
