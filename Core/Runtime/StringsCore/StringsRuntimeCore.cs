namespace RuntimeCore.Strings;

public sealed class StringsRuntimeCore : IRuntimeCore
{
    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings, ["c"] = DefineCBindings, ["pascal"] = DefinePascalBindings,
            ["plm-bounded"] = DefinePlmBindings, ["modula-2-bounded"] = DefineModula2Bindings, ["ratfor-c11"] = DefineRatforBindings
        };

    private static readonly string[] Functions = ["rb_string_length", "rb_string_copy", "rb_string_concat", "rb_string_equals", "rb_string_utf8_valid"];
    public RuntimeCoreDefinition Definition { get; } = new("strings", "String values", "Bounded UTF-8 string operations and strict UTF-8 validation for C strings.", [], Functions, SupportedLanguageIds: ["basic", "c", "pascal", "plm-bounded", "modula-2-bounded", "ratfor-c11"]);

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
        "basic", "String", "Integer", "Boolean", ["LEN", "STRCOPY", "STRCAT", "STREQUALS", "UTF8VALID"]);

    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding(
        "c", "const char *", "size_t", "int", Functions);

    private static RuntimeLanguageBinding DefinePascalBindings() => FeatureBinding(
        "pascal", "String", "Integer", "Boolean", ["Length", "CopyString", "ConcatString", "StringEqual", "Utf8Valid"]);

    private static RuntimeLanguageBinding DefinePlmBindings() => DefineExtendedBindings("plm-bounded", "BYTE[]", "INTEGER", "INTEGER");
    private static RuntimeLanguageBinding DefineModula2Bindings() => DefineExtendedBindings("modula-2-bounded", "ARRAY OF CHAR", "INTEGER", "INTEGER");
    private static RuntimeLanguageBinding DefineRatforBindings() => DefineExtendedBindings("ratfor-c11", "const char *", "size_t", "int");

    private static RuntimeLanguageBinding DefineExtendedBindings(string languageId, string text, string length, string result) =>
        new(languageId, [new("STRING", "char *", "NUL-terminated UTF-8 byte sequence in generated C.")],
        [
            new(RuntimeLanguageMemberKind.Function, "STRING_LENGTH", [new("value", text)], length, GeneratedCName: Functions[0]),
            new(RuntimeLanguageMemberKind.Function, "STRING_COPY", [new("output", text), new("capacity", length), new("value", text)], result, GeneratedCName: Functions[1]),
            new(RuntimeLanguageMemberKind.Function, "STRING_CONCAT", [new("output", text), new("capacity", length), new("left", text), new("right", text)], result, GeneratedCName: Functions[2]),
            new(RuntimeLanguageMemberKind.Function, "STRING_EQUALS", [new("left", text), new("right", text)], result, GeneratedCName: Functions[3]),
            new(RuntimeLanguageMemberKind.Function, "STRING_UTF8_VALID", [new("value", text)], result, "Return one only when value is valid UTF-8.", Functions[4])
        ]);

    private static RuntimeLanguageBinding FeatureBinding(
        string languageId, string text, string integer, string success, IReadOnlyList<string> names) =>
        new(languageId, [new("String", "char *", "NUL-terminated UTF-8 byte sequence in generated C.")],
        [
            new(RuntimeLanguageMemberKind.Function, names[0], [new("value", text)], integer, GeneratedCName: Functions[0]),
            new(RuntimeLanguageMemberKind.Function, names[1], [new("output", "char *"), new("capacity", integer), new("value", text)], success, GeneratedCName: Functions[1]),
            new(RuntimeLanguageMemberKind.Function, names[2], [new("output", "char *"), new("capacity", integer), new("left", text), new("right", text)], success, GeneratedCName: Functions[2]),
            new(RuntimeLanguageMemberKind.Function, names[3], [new("left", text), new("right", text)], success, GeneratedCName: Functions[3]),
            new(RuntimeLanguageMemberKind.Function, names[4], [new("value", text)], success, "Return one only when value is valid UTF-8.", Functions[4])
        ]);

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <stddef.h>
        #include <string.h>
        static size_t rb_string_length(const char *value) { return value ? strlen(value) : 0; }
        static int rb_string_copy(char *output, size_t capacity, const char *value) {
            if (!output || capacity == 0 || !value) return 0;
            size_t length = strlen(value);
            if (length >= capacity) return 0;
            memmove(output, value, length + 1u); return 1;
        }
        static int rb_string_concat(char *output, size_t capacity, const char *left, const char *right) {
            if (!output || capacity == 0 || !left || !right) return 0;
            size_t leftLength = strlen(left), rightLength = strlen(right);
            if (leftLength >= capacity || rightLength >= capacity - leftLength) return 0;
            memmove(output, left, leftLength);
            memmove(output + leftLength, right, rightLength + 1u); return 1;
        }
        static int rb_string_equals(const char *left, const char *right) {
            return left && right && strcmp(left, right) == 0;
        }
        static int rb_string_utf8_valid(const char *value) {
            if (!value) return 0;
            const unsigned char *bytes = (const unsigned char *)value;
            size_t length = strlen(value), index = 0;
            while (index < length) {
                unsigned char first = bytes[index++];
                if (first <= 0x7Fu) continue;
                if (first >= 0xC2u && first <= 0xDFu) {
                    if (index >= length || bytes[index] < 0x80u || bytes[index] > 0xBFu) return 0;
                    index += 1;
                } else if (first >= 0xE0u && first <= 0xEFu) {
                    if (length - index < 2) return 0;
                    unsigned char second = bytes[index], third = bytes[index + 1];
                    if (second < 0x80u || second > 0xBFu || third < 0x80u || third > 0xBFu) return 0;
                    if ((first == 0xE0u && second < 0xA0u) || (first == 0xEDu && second > 0x9Fu)) return 0;
                    index += 2;
                } else if (first >= 0xF0u && first <= 0xF4u) {
                    if (length - index < 3) return 0;
                    unsigned char second = bytes[index], third = bytes[index + 1], fourth = bytes[index + 2];
                    if (second < 0x80u || second > 0xBFu || third < 0x80u || third > 0xBFu || fourth < 0x80u || fourth > 0xBFu) return 0;
                    if ((first == 0xF0u && second < 0x90u) || (first == 0xF4u && second > 0x8Fu)) return 0;
                    index += 3;
                } else return 0;
            }
            return 1;
        }
        """;
}
