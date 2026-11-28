# XML tools for Pascal

`XmlValid(xmlText)` returns true when the text contains well-formed XML. `XmlXsdValid(xmlText, schemaPath)` checks it against an XSD schema file. `XmlXPath(xmlText, expression)` returns the first matching node's text, or no value when the XML, query, or match is unavailable. `XmlXslt(xmlText, stylesheetPath, outputPath)` applies an XSLT stylesheet and saves the result. Each operation that returns a Boolean reports success with true.

XML input is parsed without network access. XSD schemas and XSLT stylesheets that use external includes or imports are rejected. XSLT transformations cannot read or write local or network files; the requested output path is still used for the result. Use Clang with the libxml2 and libxslt development libraries installed; the Visual Studio C compiler is not supported for this runtime.

