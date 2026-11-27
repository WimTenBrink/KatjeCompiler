namespace RuntimeCore.Booleans;

public sealed class BooleansRuntimeCore : IRuntimeCore
{
    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings, ["c"] = DefineCBindings, ["pascal"] = DefinePascalBindings,
            ["plm-bounded"] = DefinePlmBindings, ["modula-2-bounded"] = DefineModula2Bindings, ["ratfor-c11"] = DefineRatforBindings
        };

    private static readonly string[] Functions = ["rb_boolean_parse", "rb_boolean_format"];
    public RuntimeCoreDefinition Definition { get; } = new("booleans", "Boolean values", "Case-insensitive true/false parsing and stable boolean text formatting.", [], Functions, SupportedLanguageIds: ["basic", "c", "pascal", "plm-bounded", "modula-2-bounded", "ratfor-c11"]);

    public IReadOnlyDictionary<string, RuntimeLanguageBinding> DefineLanguageBindings() =>
        new Dictionary<string, RuntimeLanguageBinding>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings(),
            ["c"] = DefineCBindings(),
            ["pascal"] = DefinePascalBindings(),
            ["plm-bounded"] = DefinePlmBindings(),
            ["modula-2-bounded"] = DefineModula2Bindings(),
            ["ratfor-c11"] = DefineRatforBindings()
        };

    private static RuntimeLanguageBinding DefineBasicBindings() => FeatureBinding(
        "basic", "Boolean", "String", "Boolean", ["PARSEBOOLEAN", "BOOLEAN$"]);

    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding(
        "c", "int", "const char *", "int", Functions);

    private static RuntimeLanguageBinding DefinePascalBindings() => FeatureBinding(
        "pascal", "Boolean", "String", "Boolean", ["ParseBoolean", "BooleanToString"]);

    private static RuntimeLanguageBinding DefinePlmBindings() => DefineExtendedBindings("plm-bounded", "INTEGER", "BYTE[]");
    private static RuntimeLanguageBinding DefineModula2Bindings() => DefineExtendedBindings("modula-2-bounded", "BOOLEAN", "ARRAY OF CHAR");
    private static RuntimeLanguageBinding DefineRatforBindings() => new("ratfor-c11", [new("int", "int")],
        [
            new(RuntimeLanguageMemberKind.Function, "PARSE_BOOLEAN", [new("text", "const char *"), new("value", "int *")], "int", GeneratedCName: Functions[0]),
            new(RuntimeLanguageMemberKind.Function, "BOOLEAN_TEXT", [new("value", "int")], "const char *", GeneratedCName: Functions[1])
        ]);

    private static RuntimeLanguageBinding DefineExtendedBindings(string languageId, string boolean, string text) =>
        new(languageId, [new(boolean, "int", "Represented as 0 or 1 in generated C.")],
        [
            new(RuntimeLanguageMemberKind.Function, "PARSE_BOOLEAN", [new("text", text), new("value", boolean, "Output value; unchanged when parsing fails.")], "INTEGER", GeneratedCName: Functions[0]),
            new(RuntimeLanguageMemberKind.Function, "BOOLEAN_TEXT", [new("value", boolean)], text, GeneratedCName: Functions[1])
        ]);

    private static RuntimeLanguageBinding FeatureBinding(
        string languageId, string boolean, string text, string result, IReadOnlyList<string> names) =>
        new(languageId, [new(boolean, "int", "Represented as 0 or 1 in generated C.")],
        [
            new(RuntimeLanguageMemberKind.Function, names[0], [new("text", text), new("value", boolean)], result, GeneratedCName: Functions[0]),
            new(RuntimeLanguageMemberKind.Function, names[1], [new("value", boolean)], languageId == "c" ? "const char *" : "String", GeneratedCName: Functions[1])
        ]);

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <ctype.h>
        #include <stddef.h>
        #include <string.h>
        static int rb_boolean_text_equals(const char *text, size_t length, const char *expected) {
            if (strlen(expected) != length) return 0;
            for (size_t i = 0; i < length; ++i)
                if (tolower((unsigned char)text[i]) != (unsigned char)expected[i]) return 0;
            return 1;
        }
        static int rb_boolean_parse(const char *text, int *value) {
            if (!text || !value) return 0;
            while (*text && isspace((unsigned char)*text)) ++text;
            size_t length = strlen(text);
            while (length && isspace((unsigned char)text[length - 1])) --length;
            if ((rb_boolean_text_equals(text, length, "true")) || (length == 1 && text[0] == '1')) { *value = 1; return 1; }
            if ((rb_boolean_text_equals(text, length, "false")) || (length == 1 && text[0] == '0')) { *value = 0; return 1; }
            return 0;
        }
        static const char *rb_boolean_format(int value) { return value ? "true" : "false"; }
        """;
}
