namespace RuntimeCore.Strings;

public sealed class StringsRuntimeCore : IRuntimeCore
{
    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings, ["c"] = DefineCBindings, ["pascal"] = DefinePascalBindings,
            ["plm-bounded"] = DefinePlmBindings, ["modula-2-bounded"] = DefineModula2Bindings, ["ratfor-c11"] = DefineRatforBindings
        };

    private static readonly string[] Functions = ["rb_string_length", "rb_string_copy", "rb_string_concat", "rb_string_equals"];
    public RuntimeCoreDefinition Definition { get; } = new("strings", "String values", "Bounded string length, copy, concatenation, and equality operations for C strings.", [], Functions, SupportedLanguageIds: ["basic", "c", "pascal", "plm-bounded", "modula-2-bounded", "ratfor-c11"]);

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
        "basic", "String", "Integer", "Boolean", ["LEN", "STRCOPY", "STRCAT", "STREQUALS"]);

    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding(
        "c", "const char *", "size_t", "int", Functions);

    private static RuntimeLanguageBinding DefinePascalBindings() => FeatureBinding(
        "pascal", "String", "Integer", "Boolean", ["Length", "CopyString", "ConcatString", "StringEqual"]);

    private static RuntimeLanguageBinding DefinePlmBindings() => DefineExtendedBindings("plm-bounded", "BYTE[]", "INTEGER", "INTEGER");
    private static RuntimeLanguageBinding DefineModula2Bindings() => DefineExtendedBindings("modula-2-bounded", "ARRAY OF CHAR", "INTEGER", "INTEGER");
    private static RuntimeLanguageBinding DefineRatforBindings() => DefineExtendedBindings("ratfor-c11", "const char *", "size_t", "int");

    private static RuntimeLanguageBinding DefineExtendedBindings(string languageId, string text, string length, string result) =>
        new(languageId, [new("STRING", "char *", "NUL-terminated UTF-8 byte sequence in generated C.")],
        [
            new(RuntimeLanguageMemberKind.Function, "STRING_LENGTH", [new("value", text)], length, GeneratedCName: Functions[0]),
            new(RuntimeLanguageMemberKind.Function, "STRING_COPY", [new("output", text), new("capacity", length), new("value", text)], result, GeneratedCName: Functions[1]),
            new(RuntimeLanguageMemberKind.Function, "STRING_CONCAT", [new("output", text), new("capacity", length), new("left", text), new("right", text)], result, GeneratedCName: Functions[2]),
            new(RuntimeLanguageMemberKind.Function, "STRING_EQUALS", [new("left", text), new("right", text)], result, GeneratedCName: Functions[3])
        ]);

    private static RuntimeLanguageBinding FeatureBinding(
        string languageId, string text, string integer, string success, IReadOnlyList<string> names) =>
        new(languageId, [new("String", "char *", "NUL-terminated UTF-8 byte sequence in generated C.")],
        [
            new(RuntimeLanguageMemberKind.Function, names[0], [new("value", text)], integer, GeneratedCName: Functions[0]),
            new(RuntimeLanguageMemberKind.Function, names[1], [new("output", "char *"), new("capacity", integer), new("value", text)], success, GeneratedCName: Functions[1]),
            new(RuntimeLanguageMemberKind.Function, names[2], [new("output", "char *"), new("capacity", integer), new("left", text), new("right", text)], success, GeneratedCName: Functions[2]),
            new(RuntimeLanguageMemberKind.Function, names[3], [new("left", text), new("right", text)], success, GeneratedCName: Functions[3])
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
        """;
}
