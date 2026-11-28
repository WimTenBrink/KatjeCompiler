# Read and transform XML

```c
#include <stdio.h>

int main(void) {
    const char *document = "<note><to>Ada</to></note>";
    printf("Well formed: %d\n", rb_xml_validate(document));
    printf("Recipient: %s\n", rb_xml_xpath_text(document, "/note/to"));
    printf("Matches schema: %d\n", rb_xml_validate_xsd(document, "note.xsd"));
    printf("Transformed: %d\n", rb_xml_transform_xslt(document, "note.xsl", "note-output.xml"));
    return 0;
}
```

Place `note.xsd` and `note.xsl` beside the program. XSD and XSLT files must not import or include other files.
