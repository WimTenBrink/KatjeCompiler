namespace RuntimeCore.Arguments;

public sealed class ArgumentsRuntimeCore : IRuntimeCore
{
    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings, ["c"] = DefineCBindings, ["pascal"] = DefinePascalBindings,
            ["plm-bounded"] = DefinePlmBindings, ["modula-2-bounded"] = DefineModula2Bindings,
            ["ratfor-c11"] = DefineRatforBindings, ["awk-bounded"] = DefineAwkBindings
        };

    private static readonly string[] Functions = ["rb_args_init", "rb_args_count", "rb_args_get", "rb_args_has_flag", "rb_args_option", "rb_env_get"];

    public RuntimeCoreDefinition Definition { get; } = new(
        "arguments", "Command-line arguments", "Access to command-line arguments, options, flags, and environment variables.", [], Functions,
        SupportedLanguageIds: ["basic", "c", "pascal", "plm-bounded", "modula-2-bounded", "ratfor-c11", "awk-bounded"]);

    public IReadOnlyDictionary<string, RuntimeLanguageBinding> DefineLanguageBindings() =>
        new Dictionary<string, RuntimeLanguageBinding>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings(),
            ["c"] = DefineCBindings(),
            ["pascal"] = DefinePascalBindings(),
            ["plm-bounded"] = DefinePlmBindings(),
            ["modula-2-bounded"] = DefineModula2Bindings(),
            ["ratfor-c11"] = DefineRatforBindings(),
            ["awk-bounded"] = DefineAwkBindings()
        };

    private static RuntimeLanguageBinding DefineBasicBindings() => FeatureBinding(
        "basic", "String", "Integer", ["ARGINIT", "ARGCOUNT", "ARGV$", "ARGHASFLAG", "ARGOPTION$", "ENV$"]);
    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding("c", "const char *", "int", Functions);
    private static RuntimeLanguageBinding DefinePascalBindings() => FeatureBinding("pascal", "String", "Integer", Functions);
    private static RuntimeLanguageBinding DefinePlmBindings() => FeatureBinding("plm-bounded", "String", "Integer", Functions);
    private static RuntimeLanguageBinding DefineModula2Bindings() => FeatureBinding(
        "modula-2-bounded", "ARRAY OF CHAR", "INTEGER",
        ["ARG_INIT", "ARG_COUNT", "ARG", "ARG_HAS_FLAG", "ARG_OPTION", "ENV_GET"]);
    private static RuntimeLanguageBinding DefineRatforBindings() => FeatureBinding("ratfor-c11", "String", "Integer", Functions);
    private static RuntimeLanguageBinding DefineAwkBindings() => FeatureBinding("awk-bounded", "String", "Integer", Functions);

    private static RuntimeLanguageBinding FeatureBinding(
        string languageId, string text, string integer, IReadOnlyList<string> names)
    {
        RuntimeLanguageParameter Parameter(string name, string type, bool optional = false) => new(name, type, Optional: optional);
        RuntimeLanguageMember[] members =
        [
            new(RuntimeLanguageMemberKind.Procedure, names[0], [Parameter("argc", integer), Parameter("argv", "char **")], GeneratedCName: Functions[0]),
            new(RuntimeLanguageMemberKind.Function, names[1], [], integer, GeneratedCName: Functions[1]),
            new(RuntimeLanguageMemberKind.Function, names[2], [Parameter("index", integer)], text, GeneratedCName: Functions[2]),
            new(RuntimeLanguageMemberKind.Function, names[3], [Parameter("flag", text)], "Boolean", GeneratedCName: Functions[3]),
            new(RuntimeLanguageMemberKind.Function, names[4], [Parameter("name", text), Parameter("defaultValue", text, true)], text, GeneratedCName: Functions[4]),
            new(RuntimeLanguageMemberKind.Function, names[5], [Parameter("name", text)], text, GeneratedCName: Functions[5])
        ];
        return new(languageId, [new(text, "char *"), new(integer, "int"), new("Boolean", "int")], members);
    }

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <stddef.h>
        #include <stdlib.h>
        #include <string.h>
        static int rb_args_argc;
        static char **rb_args_argv;
        static void rb_args_init(int argc, char **argv) { rb_args_argc = argc > 0 ? argc - 1 : 0; rb_args_argv = argv ? argv + 1 : NULL; }
        static int rb_args_count(void) { return rb_args_argc; }
        static const char *rb_args_get(int index) { return index >= 0 && index < rb_args_argc && rb_args_argv[index] ? rb_args_argv[index] : ""; }
        static int rb_args_has_flag(const char *flag) {
            if (!flag) return 0;
            for (int i = 0; i < rb_args_argc; ++i) if (strcmp(rb_args_argv[i], flag) == 0) return 1;
            return 0;
        }
        static const char *rb_args_option(const char *name, const char *default_value) {
            if (!name) return default_value ? default_value : "";
            const char *key = name[0] == '-' && name[1] == '-' ? name + 2 : name;
            size_t key_length = strlen(key);
            for (int i = 0; i < rb_args_argc; ++i) {
                const char *argument = rb_args_argv[i];
                if (argument[0] != '-' || argument[1] != '-') continue;
                const char *value = argument + 2;
                if (strncmp(value, key, key_length) != 0) continue;
                if (value[key_length] == '=') return value + key_length + 1;
                if (value[key_length] == '\0' && i + 1 < rb_args_argc) return rb_args_argv[i + 1];
            }
            return default_value ? default_value : "";
        }
        static const char *rb_env_get(const char *name) { const char *value = name ? getenv(name) : NULL; return value ? value : ""; }
        """;
}
