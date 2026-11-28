# Make a ZIP file and compress a file

```c
#include <stdio.h>

int main(void) {
    printf("Creating archive: %d\n", rb_zip_create("hello.zip"));
    printf("Adding text: %d\n", rb_zip_add_text("welcome.txt", "Hello from C!"));
    printf("Finishing archive: %d\n", rb_zip_close());
    printf("Compressed: %d\n", rb_deflate_compress_file("notes.txt", "notes.deflate"));
    printf("Restored: %d\n", rb_deflate_decompress_file("notes.deflate", "notes-copy.txt"));
    return 0;
}
```

Place `notes.txt` beside the program first. A return value of `1` means the operation succeeded.
