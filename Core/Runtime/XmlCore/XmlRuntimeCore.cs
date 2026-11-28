namespace RuntimeCore.Xml;

public sealed class XmlRuntimeCore : IRuntimeCore
{
    private static readonly string[] Functions = ["rb_xml_validate", "rb_xml_validate_xsd", "rb_xml_transform_xslt", "rb_xml_xpath_text"];
    private static readonly string[] BasicNames = ["XMLVALID", "XMLXSDVALID", "XMLXSLT", "XMLXPATH$"];
    private static readonly string[] PascalNames = ["XmlValid", "XmlXsdValid", "XmlXslt", "XmlXPath"];

    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = () => DefineBinding("basic", BasicNames, "String", "Boolean"),
            ["c"] = () => DefineBinding("c", Functions, "const char *", "int"),
            ["pascal"] = () => DefineBinding("pascal", PascalNames, "String", "Boolean")
        };

    public RuntimeCoreDefinition Definition { get; } = new(
        "xml", "XML tools", "Parse XML, validate documents against XSD schemas, query with XPath, and transform with XSLT.", [], Functions,
        SupportedLanguageIds: ["basic", "c", "pascal"]);

    private static RuntimeLanguageBinding DefineBinding(string languageId, IReadOnlyList<string> names, string text, string boolean)
    {
        RuntimeLanguageMember Member(int index, IReadOnlyList<RuntimeLanguageParameter> parameters, string result, string description) =>
            new(RuntimeLanguageMemberKind.Function, names[index], parameters, result, description, Functions[index]);
        RuntimeLanguageParameter Text(string name) => new(name, text);
        return new RuntimeLanguageBinding(languageId, [], [
            Member(0, [Text("xmlText")], boolean, "Check that text is well-formed XML."),
            Member(1, [Text("xmlText"), Text("schemaPath")], boolean, "Check XML text against an XSD schema file."),
            Member(2, [Text("xmlText"), Text("stylesheetPath"), Text("outputPath")], boolean, "Transform XML text with an XSLT stylesheet and write the result."),
            Member(3, [Text("xmlText"), Text("xpathExpression")], text, "Return the text value of the first XPath match, or no value if there is no match.")
        ]);
    }

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <limits.h>
        #include <stddef.h>
        #include <string.h>
        #include <libxml/parser.h>
        #include <libxml/xpath.h>
        #include <libxml/xmlschemas.h>
        #include <libxslt/transform.h>
        #include <libxslt/xsltutils.h>
        #include <libxslt/security.h>
        static xmlDocPtr rb_xml_parse_text(const char *text) {
            if (!text) return NULL;
            size_t length = strlen(text);
            if (length > INT_MAX) return NULL;
            return xmlReadMemory(text, (int)length, "input.xml", NULL, XML_PARSE_NONET | XML_PARSE_NOERROR | XML_PARSE_NOWARNING);
        }
        static int rb_xml_validate(const char *text) {
            xmlDocPtr document = rb_xml_parse_text(text);
            if (!document) return 0;
            xmlFreeDoc(document);
            return 1;
        }
        static int rb_xml_validate_xsd(const char *text, const char *schema_path) {
            if (!schema_path || !*schema_path) return 0;
            xmlDocPtr document = rb_xml_parse_text(text);
            if (!document) return 0;
            xmlDocPtr schema_document = xmlReadFile(schema_path, NULL, XML_PARSE_NONET | XML_PARSE_NOERROR | XML_PARSE_NOWARNING);
            if (!schema_document) { xmlFreeDoc(document); return 0; }
            xmlNodePtr schema_root = xmlDocGetRootElement(schema_document);
            for (xmlNodePtr node = schema_root ? schema_root->children : NULL; node; node = node->next) {
                int schema_reference = node->type == XML_ELEMENT_NODE && node->ns &&
                    xmlStrEqual(node->ns->href, (const xmlChar *)"http://www.w3.org/2001/XMLSchema") &&
                    (xmlStrEqual(node->name, (const xmlChar *)"include") || xmlStrEqual(node->name, (const xmlChar *)"import") || xmlStrEqual(node->name, (const xmlChar *)"redefine"));
                if (schema_reference) { xmlFreeDoc(schema_document); xmlFreeDoc(document); return 0; }
            }
            xmlSchemaParserCtxtPtr parser = xmlSchemaNewDocParserCtxt(schema_document);
            xmlSchemaPtr schema = parser ? xmlSchemaParse(parser) : NULL;
            xmlFreeDoc(schema_document);
            xmlSchemaValidCtxtPtr validator = schema ? xmlSchemaNewValidCtxt(schema) : NULL;
            int valid = validator ? xmlSchemaValidateDoc(validator, document) == 0 : 0;
            if (validator) xmlSchemaFreeValidCtxt(validator);
            if (schema) xmlSchemaFree(schema);
            if (parser) xmlSchemaFreeParserCtxt(parser);
            xmlFreeDoc(document);
            return valid;
        }
        static int rb_xml_transform_xslt(const char *text, const char *stylesheet_path, const char *output_path) {
            if (!stylesheet_path || !*stylesheet_path || !output_path || !*output_path) return 0;
            xmlDocPtr document = rb_xml_parse_text(text);
            if (!document) return 0;
            xmlDocPtr stylesheet_document = xmlReadFile(stylesheet_path, NULL, XML_PARSE_NONET | XML_PARSE_NOERROR | XML_PARSE_NOWARNING);
            if (!stylesheet_document) { xmlFreeDoc(document); return 0; }
            xmlNodePtr stylesheet_root = xmlDocGetRootElement(stylesheet_document);
            for (xmlNodePtr node = stylesheet_root ? stylesheet_root->children : NULL; node; node = node->next) {
                int stylesheet_reference = node->type == XML_ELEMENT_NODE && node->ns &&
                    xmlStrEqual(node->ns->href, (const xmlChar *)"http://www.w3.org/1999/XSL/Transform") &&
                    (xmlStrEqual(node->name, (const xmlChar *)"include") || xmlStrEqual(node->name, (const xmlChar *)"import"));
                if (stylesheet_reference) { xmlFreeDoc(stylesheet_document); xmlFreeDoc(document); return 0; }
            }
            xsltStylesheetPtr stylesheet = xsltParseStylesheetDoc(stylesheet_document);
            if (!stylesheet) { xmlFreeDoc(stylesheet_document); xmlFreeDoc(document); return 0; }
            xsltTransformContextPtr transform = xsltNewTransformContext(stylesheet, document);
            xsltSecurityPrefsPtr security = xsltNewSecurityPrefs();
            int security_ok = transform && security &&
                xsltSetSecurityPrefs(security, XSLT_SECPREF_READ_FILE, xsltSecurityForbid) == 0 &&
                xsltSetSecurityPrefs(security, XSLT_SECPREF_WRITE_FILE, xsltSecurityForbid) == 0 &&
                xsltSetSecurityPrefs(security, XSLT_SECPREF_CREATE_DIRECTORY, xsltSecurityForbid) == 0 &&
                xsltSetSecurityPrefs(security, XSLT_SECPREF_READ_NETWORK, xsltSecurityForbid) == 0 &&
                xsltSetSecurityPrefs(security, XSLT_SECPREF_WRITE_NETWORK, xsltSecurityForbid) == 0 &&
                xsltSetCtxtSecurityPrefs(security, transform) == 0;
            xmlDocPtr result = security_ok ? xsltApplyStylesheetUser(stylesheet, document, NULL, NULL, NULL, transform) : NULL;
            int ok = result && xsltSaveResultToFilename(output_path, result, stylesheet, 0) >= 0;
            if (result) xmlFreeDoc(result);
            if (security) xsltFreeSecurityPrefs(security);
            if (transform) xsltFreeTransformContext(transform);
            xsltFreeStylesheet(stylesheet);
            xmlFreeDoc(document);
            return ok;
        }
        static const char *rb_xml_xpath_text(const char *text, const char *expression) {
            static char value[4096];
            if (!expression || !*expression) return NULL;
            xmlDocPtr document = rb_xml_parse_text(text);
            if (!document) return NULL;
            xmlXPathContextPtr context = xmlXPathNewContext(document);
            xmlXPathObjectPtr result = context ? xmlXPathEvalExpression((const xmlChar *)expression, context) : NULL;
            xmlNodeSetPtr nodes = result && result->type == XPATH_NODESET ? result->nodesetval : NULL;
            xmlNodePtr node = nodes && nodes->nodeNr > 0 ? nodes->nodeTab[0] : NULL;
            xmlChar *content = node ? xmlNodeGetContent(node) : NULL;
            const char *answer = NULL;
            if (content) {
                size_t length = strlen((const char *)content);
                if (length < sizeof value) { memcpy(value, content, length + 1u); answer = value; }
            }
            if (content) xmlFree(content);
            if (result) xmlXPathFreeObject(result);
            if (context) xmlXPathFreeContext(context);
            xmlFreeDoc(document);
            return answer;
        }
        """;
}
