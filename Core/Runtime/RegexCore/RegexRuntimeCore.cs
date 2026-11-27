namespace RuntimeCore.Regex;

public sealed class RegexRuntimeCore : IRuntimeCore
{
    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["c"] = DefineCBindings,
            ["plm-bounded"] = DefinePlmBindings, ["modula-2-bounded"] = DefineModula2Bindings, ["ratfor-c11"] = DefineRatforBindings
        };

    private static readonly string[] Functions = ["rb_regex_match", "rb_regex_search"];
    public RuntimeCoreDefinition Definition { get; } = new("regex", "Regular expressions", "Portable bounded regular-expression search.", [], Functions, SupportedLanguageIds: ["c", "plm-bounded", "modula-2-bounded", "ratfor-c11"]);

    public IReadOnlyDictionary<string, RuntimeLanguageBinding> DefineLanguageBindings() =>
        new Dictionary<string, RuntimeLanguageBinding>(StringComparer.OrdinalIgnoreCase)
        {
            ["c"] = DefineCBindings(), ["plm-bounded"] = DefinePlmBindings(),
            ["modula-2-bounded"] = DefineModula2Bindings(), ["ratfor-c11"] = DefineRatforBindings()
        };

    private static RuntimeLanguageBinding DefineCBindings() => new("c",
        [new("boolean", "int"), new("string", "const char *")],
        [
            new(RuntimeLanguageMemberKind.Function, "rb_regex_match", [new("text", "const char *"), new("pattern", "const char *")], "int", "Anchored prefix match; this is not a full regular-expression engine.", "rb_regex_match"),
            new(RuntimeLanguageMemberKind.Function, "rb_regex_search", [new("text", "const char *"), new("pattern", "const char *")], "int", "Literal substring search.", "rb_regex_search")
        ]);

    private static RuntimeLanguageBinding DefinePlmBindings() => DefineExtendedBindings("plm-bounded", "BYTE[]", "INTEGER");
    private static RuntimeLanguageBinding DefineModula2Bindings() => DefineExtendedBindings("modula-2-bounded", "ARRAY OF CHAR", "BOOLEAN");
    private static RuntimeLanguageBinding DefineRatforBindings() => DefineExtendedBindings("ratfor-c11", "const char *", "int");

    private static RuntimeLanguageBinding DefineExtendedBindings(string languageId, string text, string boolean) => new(languageId,
        [new(boolean, "int"), new("STRING", "const char *")],
        [
            new(RuntimeLanguageMemberKind.Function, "REGEX_MATCH", [new("text", text), new("pattern", text)], boolean, "Anchored prefix match; this is not a full regular-expression engine.", Functions[0]),
            new(RuntimeLanguageMemberKind.Function, "REGEX_SEARCH", [new("text", text), new("pattern", text)], boolean, "Literal substring search.", Functions[1])
        ]);

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <stddef.h>
        #include <string.h>
        static int rb_regex_match(const char *text, const char *pattern) {
            if (!text || !pattern) return 0;
            if (*pattern == '^') { ++pattern; return strncmp(text, pattern, strlen(pattern)) == 0; }
            size_t length = strlen(pattern);
            return strlen(text) >= length && strncmp(text, pattern, length) == 0;
        }
        static int rb_regex_search(const char *text, const char *pattern) {
            if (!text || !pattern) return 0;
            size_t textLength = strlen(text), patternLength = strlen(pattern);
            if (patternLength == 0) return 1;
            if (textLength < patternLength) return 0;
            for (size_t i = 0; i <= textLength - patternLength; ++i)
                if (strncmp(text + i, pattern, patternLength) == 0) return 1;
            return 0;
        }
        """;
}
