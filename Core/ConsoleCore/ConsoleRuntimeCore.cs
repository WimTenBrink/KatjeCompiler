namespace RuntimeCore.Console;

public sealed class ConsoleRuntimeCore : IRuntimeCore
{
    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["c"] = DefineCBindings, ["pascal"] = DefinePascalBindings, ["fortran77-bounded"] = DefineFortran77Bindings,
            ["algol60-bounded"] = DefineAlgol60Bindings, ["compact-forth-79"] = DefineCompactForthBindings,
            ["portable-b"] = DefinePortableBBindings, ["small-bcpl-block"] = DefineBcplBindings,
            ["cobol"] = DefineCobolBindings, ["plm-bounded"] = DefinePlmBindings, ["modula-2-bounded"] = DefineModula2Bindings,
            ["sql-c11-bounded"] = DefineSqlBindings, ["ratfor-c11"] = DefineRatforBindings,
            ["javascript-procedural-c11"] = DefineJavascriptBindings, ["tcl-procedural-c11"] = DefineTclBindings,
            ["awk-bounded"] = DefineAwkBindings
        };

    private static readonly string[] Functions = ["rb_console_write_text", "rb_console_write_number", "rb_console_write_integer", "rb_console_write_real", "rb_console_newline", "rb_console_read_line", "rb_console_read_line_value", "rb_console_read_number", "rb_console_read_token", "rb_console_discard_line"];

    public RuntimeCoreDefinition Definition { get; } = new(
        "console", "Console", "Shared standard-input and standard-output helpers for token/line reads, formatted numeric output, PRINT/WRITE, ReadLn, and WriteLn language statements.", [], Functions,
        SupportedLanguageIds: ["c", "pascal", "fortran77-bounded", "algol60-bounded", "compact-forth-79", "portable-b", "small-bcpl-block", "cobol", "plm-bounded", "modula-2-bounded", "sql-c11-bounded", "ratfor-c11", "javascript-procedural-c11", "tcl-procedural-c11", "awk-bounded"]);

    public IReadOnlyDictionary<string, RuntimeLanguageBinding> DefineLanguageBindings() =>
        new Dictionary<string, RuntimeLanguageBinding>(StringComparer.OrdinalIgnoreCase)
        {
            ["c"] = DefineCBindings(),
            ["pascal"] = DefinePascalBindings(),
            ["fortran77-bounded"] = DefineFortran77Bindings(),
            ["algol60-bounded"] = DefineAlgol60Bindings(),
            ["compact-forth-79"] = DefineCompactForthBindings(),
            ["portable-b"] = DefinePortableBBindings(),
            ["small-bcpl-block"] = DefineBcplBindings(),
            ["cobol"] = DefineCobolBindings(),
            ["plm-bounded"] = DefinePlmBindings(),
            ["modula-2-bounded"] = DefineModula2Bindings(),
            ["sql-c11-bounded"] = DefineSqlBindings(),
            ["ratfor-c11"] = DefineRatforBindings(),
            ["javascript-procedural-c11"] = DefineJavascriptBindings(),
            ["tcl-procedural-c11"] = DefineTclBindings(),
            ["awk-bounded"] = DefineAwkBindings()
        };

    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding("c", "const char *", "int", "double", Functions);
    private static RuntimeLanguageBinding DefinePascalBindings() => FeatureBinding("pascal", "String", "Integer", "Real", Functions);
    private static RuntimeLanguageBinding DefineFortran77Bindings() => FeatureBinding("fortran77-bounded", "String", "INTEGER", "REAL", Functions);
    private static RuntimeLanguageBinding DefineAlgol60Bindings() => FeatureBinding("algol60-bounded", "String", "Integer", "Real", Functions);
    private static RuntimeLanguageBinding DefineCompactForthBindings() => FeatureBinding("compact-forth-79", "String", "Integer", "Real", Functions);
    private static RuntimeLanguageBinding DefinePortableBBindings() => FeatureBinding("portable-b", "String", "Integer", "Real", Functions);
    private static RuntimeLanguageBinding DefineBcplBindings() => FeatureBinding("small-bcpl-block", "String", "Integer", "Real", Functions);
    private static RuntimeLanguageBinding DefineCobolBindings() => FeatureBinding("cobol", "String", "Integer", "Real", Functions);
    private static RuntimeLanguageBinding DefinePlmBindings() => FeatureBinding("plm-bounded", "String", "Integer", "Real", Functions);
    private static RuntimeLanguageBinding DefineModula2Bindings() => FeatureBinding(
        "modula-2-bounded", "ARRAY OF CHAR", "INTEGER", "REAL",
        ["InOut.WriteString", "RealInOut.WriteReal", "InOut.WriteInt", "RealInOut.WriteReal", "InOut.WriteLn", "InOut.ReadString", "InOut.ReadString", "InOut.ReadInt", "InOut.ReadString", "InOut.ReadLn"]);
    private static RuntimeLanguageBinding DefineSqlBindings() => FeatureBinding("sql-c11-bounded", "String", "Integer", "Real", Functions);
    private static RuntimeLanguageBinding DefineRatforBindings() => FeatureBinding("ratfor-c11", "String", "Integer", "Real", Functions);
    private static RuntimeLanguageBinding DefineJavascriptBindings() => FeatureBinding("javascript-procedural-c11", "String", "Integer", "Real", Functions);
    private static RuntimeLanguageBinding DefineTclBindings() => FeatureBinding("tcl-procedural-c11", "String", "Integer", "Real", Functions);
    private static RuntimeLanguageBinding DefineAwkBindings() => FeatureBinding("awk-bounded", "String", "Integer", "Real", Functions);

    private static RuntimeLanguageBinding FeatureBinding(
        string languageId, string text, string integer, string real, IReadOnlyList<string> names)
    {
        RuntimeLanguageMember[] members =
        [
            new(RuntimeLanguageMemberKind.Procedure, names[0], [new("text", text)], GeneratedCName: Functions[0]),
            new(RuntimeLanguageMemberKind.Procedure, names[1], [new("value", real)], GeneratedCName: Functions[1]),
            new(RuntimeLanguageMemberKind.Procedure, names[2], [new("value", integer), new("width", integer)], GeneratedCName: Functions[2]),
            new(RuntimeLanguageMemberKind.Procedure, names[3], [new("value", real), new("precision", integer)], GeneratedCName: Functions[3]),
            new(RuntimeLanguageMemberKind.Procedure, names[4], [], GeneratedCName: Functions[4]),
            new(RuntimeLanguageMemberKind.Function, names[5], [new("buffer", "char *"), new("capacity", "size_t")], "Boolean", GeneratedCName: Functions[5]),
            new(RuntimeLanguageMemberKind.Function, names[6], [], text, GeneratedCName: Functions[6]),
            new(RuntimeLanguageMemberKind.Function, names[7], [new("value", real)], "Boolean", GeneratedCName: Functions[7]),
            new(RuntimeLanguageMemberKind.Function, names[8], [new("buffer", "char *"), new("capacity", "size_t")], "Boolean", GeneratedCName: Functions[8]),
            new(RuntimeLanguageMemberKind.Procedure, names[9], [], GeneratedCName: Functions[9])
        ];
        return new(languageId, [new(text, "char *"), new(integer, "int"), new(real, "double")], members);
    }

    public IReadOnlyDictionary<string, RuntimeCFeatureDefinition> GetCFeatureDefinitions(RuntimeCoreContext context) =>
        new Dictionary<string, RuntimeCFeatureDefinition>(StringComparer.Ordinal)
        {
            ["rb_console_write_text"] = DefineWriteTextFeature(),
            ["rb_console_write_number"] = DefineWriteNumberFeature(),
            ["rb_console_write_integer"] = DefineWriteIntegerFeature(),
            ["rb_console_write_real"] = DefineWriteRealFeature(),
            ["rb_console_newline"] = DefineNewlineFeature(),
            ["rb_console_read_line"] = DefineReadLineFeature(),
            ["rb_console_read_line_value"] = DefineReadLineValueFeature(),
            ["rb_console_read_number"] = DefineReadNumberFeature(),
            ["rb_console_read_token"] = DefineReadTokenFeature(),
            ["rb_console_discard_line"] = DefineDiscardLineFeature()
        };

    private static RuntimeCFeatureDefinition DefineWriteTextFeature() => Feature(
        "rb_console_write_text",
        "static void rb_console_write_text(const char *text) { fputs(text ? text : \"\", stdout); fflush(stdout); }",
        ["#include <stdio.h>"]);

    private static RuntimeCFeatureDefinition DefineWriteNumberFeature() => Feature(
        "rb_console_write_number",
        "static void rb_console_write_number(double value) { printf(\"%.15g\", value); fflush(stdout); }",
        ["#include <stdio.h>"]);

    private static RuntimeCFeatureDefinition DefineWriteIntegerFeature() => Feature(
        "rb_console_write_integer",
        "static void rb_console_write_integer(int value, int width) { if (width > 0) printf(\"%*d\", width, value); else printf(\"%d\", value); fflush(stdout); }",
        ["#include <stdio.h>"]);

    private static RuntimeCFeatureDefinition DefineWriteRealFeature() => Feature(
        "rb_console_write_real",
        "static void rb_console_write_real(double value, int precision) { int digits = precision < 1 ? 17 : precision > 17 ? 17 : precision; printf(\"%.*g\", digits, value); fflush(stdout); }",
        ["#include <stdio.h>"]);

    private static RuntimeCFeatureDefinition DefineNewlineFeature() => Feature(
        "rb_console_newline",
        "static void rb_console_newline(void) { fputc(10, stdout); fflush(stdout); }",
        ["#include <stdio.h>"]);

    private static RuntimeCFeatureDefinition DefineReadLineFeature() => Feature("rb_console_read_line", """
        static int rb_console_read_line(char *buffer, size_t capacity) {
            if (!buffer || capacity < 2 || !fgets(buffer, (int)capacity, stdin)) return 0;
            size_t length = strlen(buffer);
            if (length == capacity - 1 && buffer[length - 1] != 10) {
                int character = getchar();
                if (character != 10 && character != EOF) {
                    while (character != 10 && character != EOF) character = getchar();
                    buffer[0] = 0;
                    return 0;
                }
            }
            while (length && (buffer[length - 1] == 10 || buffer[length - 1] == 13)) buffer[--length] = 0;
            return 1;
        }
        """, ["#include <stdio.h>", "#include <string.h>"]);

    private static RuntimeCFeatureDefinition DefineReadLineValueFeature() => Feature("rb_console_read_line_value", """
        static const char *rb_console_read_line_value(void) {
            char *line = rb_console_lines[rb_console_next_line++ % 16u];
            return rb_console_read_line(line, sizeof rb_console_lines[0]) ? line : "";
        }
        """, ["#include <stdio.h>"], ["rb_console_read_line"],
        globalDeclarations: ["static char rb_console_lines[16][4096];", "static unsigned rb_console_next_line;"]);

    private static RuntimeCFeatureDefinition DefineReadNumberFeature() => Feature("rb_console_read_number", """
        static int rb_console_read_number(double *value) {
            char buffer[256];
            char *end = NULL;
            if (!value || !rb_console_read_line(buffer, sizeof buffer)) return 0;
            errno = 0;
            double parsed = strtod(buffer, &end);
            if (!end || end == buffer || errno == ERANGE) return 0;
            while (*end && isspace((unsigned char)*end)) ++end;
            if (*end) return 0;
            *value = parsed;
            return 1;
        }
        """, ["#include <ctype.h>", "#include <errno.h>", "#include <stdlib.h>"], ["rb_console_read_line"]);

    private static RuntimeCFeatureDefinition DefineReadTokenFeature() => Feature("rb_console_read_token", """
        static int rb_console_read_token(char *buffer, size_t capacity) {
            if (!buffer || capacity == 0) return 0;
            int character;
            do { character = getchar(); } while (character != EOF && isspace((unsigned char)character));
            if (character == EOF) return 0;
            size_t length = 0;
            int overflow = 0;
            do {
                if (length + 1 < capacity) buffer[length++] = (char)character; else overflow = 1;
                character = getchar();
            } while (character != EOF && !isspace((unsigned char)character));
            buffer[length] = 0;
            if (character != EOF) ungetc(character, stdin);
            return !overflow;
        }
        """, ["#include <ctype.h>", "#include <stdio.h>"]);

    private static RuntimeCFeatureDefinition DefineDiscardLineFeature() => Feature(
        "rb_console_discard_line",
        "static void rb_console_discard_line(void) { int character; while ((character = getchar()) != 10 && character != EOF) { } }",
        ["#include <stdio.h>"]);

    private static RuntimeCFeatureDefinition Feature(
        string name,
        string code,
        IReadOnlyList<string>? includes = null,
        IReadOnlyList<string>? dependencies = null,
        IReadOnlyList<string>? globalDeclarations = null) =>
        new(name, code, dependencies, Includes: includes, GlobalDeclarations: globalDeclarations);
}
