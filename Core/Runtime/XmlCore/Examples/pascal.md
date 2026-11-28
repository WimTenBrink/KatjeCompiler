# Read and transform XML

```pascal
BEGIN
  WriteLn('Well formed: ', XmlValid('<note><to>Ada</to></note>'));
  WriteLn('Recipient: ', XmlXPath('<note><to>Ada</to></note>', '/note/to'));
  WriteLn('Matches schema: ', XmlXsdValid('<note><to>Ada</to></note>', 'note.xsd'));
  WriteLn('Transformed: ', XmlXslt('<note><to>Ada</to></note>', 'note.xsl', 'note-output.xml'));
END.
```

Place `note.xsd` and `note.xsl` beside the program. XSD and XSLT files must not import or include other files.
