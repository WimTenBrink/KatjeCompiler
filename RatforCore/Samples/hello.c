#include <ctype.h>
#include <errno.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <stddef.h>
static void rb_console_write_text(const char *text) { fputs(text ? text : "", stdout); fflush(stdout); }

static void rb_console_write_integer(int value, int width) { if (width > 0) printf("%*d", width, value); else printf("%d", value); fflush(stdout); }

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
























































































static void rb_console_write_text(const char *);
static int rb_console_read_number(double *);
static void rb_console_write_integer(int, int);
static void rb_console_newline(void);
#define LIMIT 5

int main(void)
{
double adjustment=0.0;
int total=0;
int i;
rb_console_write_text("Enter 3 as the adjustment: ");
if (!rb_console_read_number(&adjustment))
{
    adjustment=0.0;
}
total=(int)adjustment;
for (i=1;i<=LIMIT;i++)
{
    if (i==3)
    {
        continue;
    }
    total+=i;
}
switch (total)
{
    case 12:
    rb_console_write_text("RATFOR total = ");
    rb_console_write_integer(total,0);
    rb_console_newline();
    break;
    default:
    rb_console_write_text("unexpected total");
    rb_console_newline();
}
}
