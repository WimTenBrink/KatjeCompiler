# Read and transform XML

```basic
DOCUMENT$ = "<note><to>Ada</to></note>"
WELLFORMED = XMLVALID(DOCUMENT$)
RECIPIENT$ = XMLXPATH$(DOCUMENT$, "/note/to")
MATCHES = XMLXSDVALID(DOCUMENT$, "note.xsd")
TRANSFORMED = XMLXSLT(DOCUMENT$, "note.xsl", "note-output.xml")
PRINT "Well formed: "; WELLFORMED
PRINT "Recipient: "; RECIPIENT$
PRINT "Matches schema: "; MATCHES
PRINT "Transformed: "; TRANSFORMED
```

The schema and stylesheet are files next to the program. XSD and XSLT files must not import or include other files.
