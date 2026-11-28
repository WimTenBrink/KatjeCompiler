```c
int main(void) {
    if (!rb_event_init()) return 1;
    puts("Type a character; close the window to quit.");
    const char *character = rb_keyboard_read_character();
    if (character[0] != '\0') printf("You typed: %s\n", character);
    rb_event_shutdown();
    return 0;
}
```
