namespace RuntimeCore.File;

public sealed class FileRuntimeCore : IRuntimeCore
{
    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["c"] = DefineCBindings, ["awk-bounded"] = DefineAwkBindings
        };

    private static readonly string[] Functions = ["rb_file_open", "rb_file_close", "rb_file_read_line", "rb_file_write_text", "rb_file_eof"];

    public RuntimeCoreDefinition Definition { get; } = new(
        "file", "File I/O", "Portable buffered file open, line read/write, EOF, and close helpers.", [], Functions, SupportedLanguageIds: ["c", "awk-bounded"]);

    public IReadOnlyDictionary<string, RuntimeLanguageBinding> DefineLanguageBindings() =>
        new Dictionary<string, RuntimeLanguageBinding>(StringComparer.OrdinalIgnoreCase)
        {
            ["c"] = DefineCBindings(),
            ["awk-bounded"] = DefineAwkBindings()
        };

    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding("c", "const char *", "int", "size_t", Functions);
    private static RuntimeLanguageBinding DefineAwkBindings() => FeatureBinding("awk-bounded", "String", "Integer", "Integer", ["open", "close", "read", "write", "eof"]);

    private static RuntimeLanguageBinding FeatureBinding(
        string languageId, string text, string channel, string capacity, IReadOnlyList<string> names) =>
        new(languageId, [new("file-channel", channel), new("string", "char *")],
        [
            new(RuntimeLanguageMemberKind.Function, names[0], [new("channel", channel), new("path", text), new("mode", text)], "Boolean", GeneratedCName: Functions[0]),
            new(RuntimeLanguageMemberKind.Function, names[1], [new("channel", channel)], "Boolean", GeneratedCName: Functions[1]),
            new(RuntimeLanguageMemberKind.Function, names[2], [new("channel", channel), new("buffer", "char *"), new("capacity", capacity)], "Boolean", GeneratedCName: Functions[2]),
            new(RuntimeLanguageMemberKind.Function, names[3], [new("channel", channel), new("text", text)], "Boolean", GeneratedCName: Functions[3]),
            new(RuntimeLanguageMemberKind.Function, names[4], [new("channel", channel)], "Boolean", GeneratedCName: Functions[4])
        ]);

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <stdio.h>
        #include <string.h>
        static FILE *rb_file_handles[32];
        static FILE *rb_file_open_native(const char *path, const char *mode) {
        #ifdef _MSC_VER
            FILE *file = NULL;
            if (fopen_s(&file, path, mode) != 0) return NULL;
            return file;
        #else
            return fopen(path, mode);
        #endif
        }
        static int rb_file_open(int channel, const char *path, const char *mode) {
            if (channel < 0 || channel >= 32 || !path || !mode) return 0;
            if (rb_file_handles[channel]) { fclose(rb_file_handles[channel]); rb_file_handles[channel] = NULL; }
            const char *native_mode = strcmp(mode, "I") == 0 ? "r" : strcmp(mode, "A") == 0 ? "a" : strcmp(mode, "B") == 0 ? "rb" : "w";
            rb_file_handles[channel] = rb_file_open_native(path, native_mode);
            return rb_file_handles[channel] != NULL;
        }
        static int rb_file_close(int channel) {
            if (channel < 0 || channel >= 32 || !rb_file_handles[channel]) return 0;
            int result = fclose(rb_file_handles[channel]); rb_file_handles[channel] = NULL; return result == 0;
        }
        static int rb_file_read_line(int channel, char *buffer, size_t capacity) {
            if (channel < 0 || channel >= 32 || !rb_file_handles[channel] || !buffer || capacity == 0 || !fgets(buffer, (int)capacity, rb_file_handles[channel])) return 0;
            size_t length = strlen(buffer);
            while (length && (buffer[length - 1] == 10 || buffer[length - 1] == 13)) buffer[--length] = 0;
            return 1;
        }
        static int rb_file_write_text(int channel, const char *text) {
            return channel >= 0 && channel < 32 && rb_file_handles[channel] && fputs(text ? text : "", rb_file_handles[channel]) >= 0;
        }
        static int rb_file_eof(int channel) {
            return channel < 0 || channel >= 32 || !rb_file_handles[channel] || feof(rb_file_handles[channel]);
        }
        """;
}
