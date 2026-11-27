namespace RuntimeCore.FloatingPoint;

public sealed class FloatingPointRuntimeCore : IRuntimeCore
{
    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings, ["c"] = DefineCBindings, ["pascal"] = DefinePascalBindings,
            ["plm-bounded"] = DefinePlmBindings, ["modula-2-bounded"] = DefineModula2Bindings, ["ratfor-c11"] = DefineRatforBindings
        };

    private static readonly string[] Functions = ["rb_float_parse", "rb_float_format"];
    public RuntimeCoreDefinition Definition { get; } = new("floating-point", "Floating-point types", "Validated decimal parsing and bounded formatting for double-precision floating-point values.", [], Functions, SupportedLanguageIds: ["basic", "c", "pascal", "plm-bounded", "modula-2-bounded", "ratfor-c11"]);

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
        "basic", "Double", "String", "Integer", "String", "Integer", "Boolean", ["PARSEDOUBLE", "FORMATDOUBLE$"]);

    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding(
        "c", "double", "const char *", "int", "char *", "size_t", "int", Functions);

    private static RuntimeLanguageBinding DefinePascalBindings() => FeatureBinding(
        "pascal", "Real", "String", "Integer", "String", "Integer", "Boolean", ["ParseReal", "FormatReal"]);

    private static RuntimeLanguageBinding DefinePlmBindings() => DefineExtendedBindings(
        "plm-bounded", "REAL", "BYTE[]", "INTEGER", "BYTE[]", "INTEGER");

    private static RuntimeLanguageBinding DefineModula2Bindings() => DefineExtendedBindings(
        "modula-2-bounded", "REAL", "ARRAY OF CHAR", "INTEGER", "ARRAY OF CHAR", "INTEGER");

    private static RuntimeLanguageBinding DefineRatforBindings() => new("ratfor-c11", [new("double", "double")],
        [
            new(RuntimeLanguageMemberKind.Function, "PARSE_REAL", [new("text", "const char *"), new("value", "double *")], "int", GeneratedCName: Functions[0]),
            new(RuntimeLanguageMemberKind.Function, "FORMAT_REAL", [new("value", "double"), new("precision", "int"), new("buffer", "char *"), new("capacity", "size_t")], "int", GeneratedCName: Functions[1])
        ]);

    private static RuntimeLanguageBinding DefineExtendedBindings(
        string languageId, string real, string text, string integer, string output, string capacity) =>
        new(languageId, [new(real, "double")],
        [
            new(RuntimeLanguageMemberKind.Function, "PARSE_REAL", [new("text", text), new("value", real, "Output value; unchanged when parsing fails.")], integer, GeneratedCName: Functions[0]),
            new(RuntimeLanguageMemberKind.Function, "FORMAT_REAL", [new("value", real), new("precision", integer), new("buffer", output), new("capacity", capacity)], integer, GeneratedCName: Functions[1])
        ]);

    private static RuntimeLanguageBinding FeatureBinding(
        string languageId, string real, string text, string integer, string output, string capacity, string result, IReadOnlyList<string> names) =>
        new(languageId, [new(real, "double")],
        [
            new(RuntimeLanguageMemberKind.Function, names[0], [new("text", text), new("value", real)], result, GeneratedCName: Functions[0]),
            new(RuntimeLanguageMemberKind.Function, names[1], [new("value", real), new("precision", integer), new("buffer", output), new("capacity", capacity)], result, GeneratedCName: Functions[1])
        ]);

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <errno.h>
        #include <math.h>
        #include <stddef.h>
        #include <stdio.h>
        #include <stdlib.h>
        static int rb_float_parse(const char *text, double *value) {
            if (!text || !value) return 0;
            errno = 0; char *end = NULL; double parsed = strtod(text, &end);
            if (end == text || errno == ERANGE || !isfinite(parsed)) return 0;
            while (*end == ' ' || *end == '\t' || *end == '\r' || *end == '\n') ++end;
            if (*end) return 0;
            *value = parsed; return 1;
        }
        static int rb_float_format(double value, int precision, char *buffer, size_t capacity) {
            if (!buffer || capacity == 0 || !isfinite(value)) return 0;
            int digits = precision < 1 ? 17 : precision > 17 ? 17 : precision;
            int length = snprintf(buffer, capacity, "%.*g", digits, value);
            return length >= 0 && (size_t)length < capacity;
        }
        """;
}
