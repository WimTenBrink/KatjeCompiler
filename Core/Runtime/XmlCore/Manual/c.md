# XML tools for C

`rb_xml_validate(xmlText)` checks for well-formed XML. `rb_xml_validate_xsd(xmlText, schemaPath)` validates the text against an XSD schema file. `rb_xml_xpath_text(xmlText, expression)` returns the first matching node's text, or `NULL` when parsing, evaluating, or retrieving the value fails; values longer than 4095 bytes are not returned. `rb_xml_transform_xslt(xmlText, stylesheetPath, outputPath)` applies an XSLT stylesheet and saves the result. The validation and transformation functions return nonzero on success.

XML input is parsed without network access. XSD schemas and XSLT stylesheets that use external includes or imports are rejected. XSLT transformations cannot read or write local or network files; the requested output path is still used for the result. Programs using these functions need Clang with the libxml2 and libxslt development libraries; the Visual Studio C compiler is not supported.

