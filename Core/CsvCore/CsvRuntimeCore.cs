namespace RuntimeCore.Csv;

public sealed class CsvRuntimeCore : IRuntimeCore
{
    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase) { ["c"] = DefineCBindings };

    private static readonly string[] Functions = ["rb_csv_parse", "rb_csv_write_field", "rb_csv_write_delimiter", "rb_csv_write_newline"];

    public RuntimeCoreDefinition Definition { get; } = new(
        "csv", "CSV and TSV", "RFC-4180 delimited text parsing and escaped output helpers.", [], Functions, SupportedLanguageIds: ["c"]);

    public IReadOnlyDictionary<string, RuntimeLanguageBinding> DefineLanguageBindings() =>
        new Dictionary<string, RuntimeLanguageBinding>(StringComparer.OrdinalIgnoreCase) { ["c"] = DefineCBindings() };

    private static RuntimeLanguageBinding DefineCBindings() => new("c",
        [new("string", "char *"), new("string-list", "char **")],
        [
            new(RuntimeLanguageMemberKind.Function, "rb_csv_parse", [new("line", "char *"), new("delimiter", "char"), new("fields", "char **"), new("capacity", "size_t")], "int", GeneratedCName: "rb_csv_parse"),
            new(RuntimeLanguageMemberKind.Function, "rb_csv_write_field", [new("text", "const char *"), new("delimiter", "char")], "int", GeneratedCName: "rb_csv_write_field"),
            new(RuntimeLanguageMemberKind.Function, "rb_csv_write_delimiter", [new("delimiter", "char")], "int", GeneratedCName: "rb_csv_write_delimiter"),
            new(RuntimeLanguageMemberKind.Function, "rb_csv_write_newline", [], "int", GeneratedCName: "rb_csv_write_newline")
        ]);

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <stddef.h>
        #include <stdio.h>
        #include <string.h>
        static int rb_csv_parse(char *line, char delimiter, char **fields, size_t capacity) {
            if (!line || !fields || capacity == 0 || delimiter == '\0' || delimiter == '"' || delimiter == '\r' || delimiter == '\n') return -1;
            size_t lineLength = strlen(line);
            if (lineLength && line[lineLength - 1u] == '\n') line[--lineLength] = '\0';
            if (lineLength && line[lineLength - 1u] == '\r') line[--lineLength] = '\0';
            size_t count = 0;
            char *read = line;
            char *write = line;
            for (;;) {
                if (count == capacity) return -1;
                fields[count++] = write;
                if (*read == '"') {
                    ++read;
                    for (;;) {
                        if (*read == '\0') return -1;
                        if (*read == '"') {
                            if (read[1] == '"') { *write++ = '"'; read += 2; continue; }
                            ++read;
                            if (*read != delimiter && *read != '\0') return -1;
                            break;
                        }
                        *write++ = *read++;
                    }
                } else {
                    while (*read && *read != delimiter) {
                        if (*read == '"') return -1;
                        *write++ = *read++;
                    }
                }
                if (*read == delimiter) {
                    *write++ = '\0';
                    ++read;
                    if (*read == '\0') { if (count == capacity) return -1; fields[count++] = write; *write = '\0'; return (int)count; }
                    continue;
                }
                *write = '\0';
                return (int)count;
            }
        }
        static int rb_csv_write_field(const char *text, char delimiter) {
            if (!text || delimiter == '\0' || delimiter == '"') return 0;
            int quoted = strpbrk(text, "\"\r\n") != NULL || strchr(text, delimiter) != NULL;
            if (quoted && fputc('"', stdout) == EOF) return 0;
            for (const char *cursor = text; *cursor; ++cursor) {
                if (*cursor == '"' && fputc('"', stdout) == EOF) return 0;
                if (fputc((unsigned char)*cursor, stdout) == EOF) return 0;
            }
            if (quoted && fputc('"', stdout) == EOF) return 0;
            fflush(stdout);
            return !ferror(stdout);
        }
        static int rb_csv_write_delimiter(char delimiter) { int result = fputc((unsigned char)delimiter, stdout); fflush(stdout); return result != EOF; }
        static int rb_csv_write_newline(void) { int result = fputc('\n', stdout); fflush(stdout); return result != EOF; }
        """;
}
