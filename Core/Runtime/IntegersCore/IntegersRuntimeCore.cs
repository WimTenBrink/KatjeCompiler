namespace RuntimeCore.Integers;

public sealed class IntegersRuntimeCore : IRuntimeCore
{
    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings, ["c"] = DefineCBindings, ["pascal"] = DefinePascalBindings,
            ["plm-bounded"] = DefinePlmBindings, ["modula-2-bounded"] = DefineModula2Bindings, ["ratfor-c11"] = DefineRatforBindings
        };

    private static readonly string[] Functions = ["rb_integer_parse_i64", "rb_integer_parse_u64", "rb_integer_format_i64", "rb_integer_format_u64"];
    private static readonly string[] ExtendedNames = ["PARSE_INT64", "PARSE_UINT64", "FORMAT_INT64", "FORMAT_UINT64"];

    public RuntimeCoreDefinition Definition { get; } = new(
        "integers", "Integer types", "Checked parsing and formatting for signed and unsigned 64-bit integers.", [], Functions,
        SupportedLanguageIds: ["basic", "c", "pascal", "plm-bounded", "modula-2-bounded", "ratfor-c11"]);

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
        "basic", "Long", "ULong", "String", "Boolean", "String", "Integer",
        ["PARSEINT64", "PARSEUINT64", "FORMATINT64$", "FORMATUINT64$"]);

    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding(
        "c", "int64_t", "uint64_t", "const char *", "int", "char *", "size_t", Functions);

    private static RuntimeLanguageBinding DefinePascalBindings() => FeatureBinding(
        "pascal", "Int64", "UInt64", "String", "Boolean", "String", "Integer",
        ["ParseInt64", "ParseUInt64", "FormatInt64", "FormatUInt64"]);

    private static RuntimeLanguageBinding DefinePlmBindings() => DefineExtendedBindings(
        "plm-bounded", "INT64", "UINT64", "BYTE[]", "INTEGER", "BYTE[]", "INTEGER");

    private static RuntimeLanguageBinding DefineModula2Bindings() => DefineExtendedBindings(
        "modula-2-bounded", "INTEGER64", "CARDINAL64", "ARRAY OF CHAR", "INTEGER", "ARRAY OF CHAR", "INTEGER");

    private static RuntimeLanguageBinding DefineRatforBindings() => new("ratfor-c11",
        [new("int64_t", "int64_t"), new("uint64_t", "uint64_t")],
        [
            new(RuntimeLanguageMemberKind.Function, ExtendedNames[0], [new("text", "const char *"), new("value", "int64_t *")], "int", GeneratedCName: Functions[0]),
            new(RuntimeLanguageMemberKind.Function, ExtendedNames[1], [new("text", "const char *"), new("value", "uint64_t *")], "int", GeneratedCName: Functions[1]),
            new(RuntimeLanguageMemberKind.Function, ExtendedNames[2], [new("value", "int64_t"), new("buffer", "char *"), new("capacity", "size_t")], "int", GeneratedCName: Functions[2]),
            new(RuntimeLanguageMemberKind.Function, ExtendedNames[3], [new("value", "uint64_t"), new("buffer", "char *"), new("capacity", "size_t")], "int", GeneratedCName: Functions[3])
        ]);

    private static RuntimeLanguageBinding DefineExtendedBindings(
        string languageId, string signed, string unsigned, string text, string result, string output, string capacity) =>
        new(languageId, [new(signed, "int64_t"), new(unsigned, "uint64_t")],
        [
            new(RuntimeLanguageMemberKind.Function, ExtendedNames[0], [new("text", text), new("value", signed, "Output value; unchanged when parsing fails.")], result, GeneratedCName: Functions[0]),
            new(RuntimeLanguageMemberKind.Function, ExtendedNames[1], [new("text", text), new("value", unsigned, "Output value; unchanged when parsing fails.")], result, GeneratedCName: Functions[1]),
            new(RuntimeLanguageMemberKind.Function, ExtendedNames[2], [new("value", signed), new("buffer", output), new("capacity", capacity)], result, GeneratedCName: Functions[2]),
            new(RuntimeLanguageMemberKind.Function, ExtendedNames[3], [new("value", unsigned), new("buffer", output), new("capacity", capacity)], result, GeneratedCName: Functions[3])
        ]);

    private static RuntimeLanguageBinding FeatureBinding(
        string languageId, string signed, string unsigned, string text, string result, string output, string capacity, IReadOnlyList<string> names) =>
        new(languageId, [new(signed, "int64_t"), new(unsigned, "uint64_t")],
        [
            new(RuntimeLanguageMemberKind.Function, names[0], [new("text", text), new("value", signed)], result, GeneratedCName: Functions[0]),
            new(RuntimeLanguageMemberKind.Function, names[1], [new("text", text), new("value", unsigned)], result, GeneratedCName: Functions[1]),
            new(RuntimeLanguageMemberKind.Function, names[2], [new("value", signed), new("buffer", output), new("capacity", capacity)], result, GeneratedCName: Functions[2]),
            new(RuntimeLanguageMemberKind.Function, names[3], [new("value", unsigned), new("buffer", output), new("capacity", capacity)], result, GeneratedCName: Functions[3])
        ]);

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <ctype.h>
        #include <errno.h>
        #include <inttypes.h>
        #include <stdint.h>
        #include <stdio.h>
        #include <stdlib.h>
        static int rb_integer_parse_i64(const char *text, int64_t *value) {
            if (!text || !value) return 0;
            errno = 0; char *end = NULL; intmax_t parsed = strtoimax(text, &end, 10);
            if (end == text || errno == ERANGE) return 0;
            while (*end && isspace((unsigned char)*end)) ++end;
            if (*end) return 0;
            *value = (int64_t)parsed; return 1;
        }
        static int rb_integer_parse_u64(const char *text, uint64_t *value) {
            if (!text || !value) return 0;
            const unsigned char *start = (const unsigned char *)text;
            while (*start && isspace(*start)) ++start;
            if (*start == '-') return 0;
            errno = 0; char *end = NULL; uintmax_t parsed = strtoumax(text, &end, 10);
            if (end == text || errno == ERANGE) return 0;
            while (*end && isspace((unsigned char)*end)) ++end;
            if (*end) return 0;
            *value = (uint64_t)parsed; return 1;
        }
        static int rb_integer_format_i64(int64_t value, char *buffer, size_t capacity) {
            if (!buffer || capacity == 0) return 0;
            int length = snprintf(buffer, capacity, "%" PRId64, value);
            return length >= 0 && (size_t)length < capacity;
        }
        static int rb_integer_format_u64(uint64_t value, char *buffer, size_t capacity) {
            if (!buffer || capacity == 0) return 0;
            int length = snprintf(buffer, capacity, "%" PRIu64, value);
            return length >= 0 && (size_t)length < capacity;
        }
        """;
}
