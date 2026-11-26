namespace RuntimeCore.Json;

public sealed class JsonRuntimeCore : IRuntimeCore
{
    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings, ["c"] = DefineCBindings, ["pascal"] = DefinePascalBindings,
            ["plm-bounded"] = DefinePlmBindings, ["modula-2-bounded"] = DefineModula2Bindings,
            ["ratfor-c11"] = DefineRatforBindings, ["awk-bounded"] = DefineAwkBindings
        };

    private static readonly string[] Functions = [
        "rb_json_read_file", "rb_json_write_file", "rb_json_get_string", "rb_json_get_number",
        "rb_json_get_boolean", "rb_json_encode_string", "rb_json_write_string_file", "rb_json_load",
        "rb_json_save", "rb_json_get_text", "rb_json_encode", "rb_json_get_string_path", "rb_json_get_number_path",
        "rb_json_begin_object", "rb_json_kv_string", "rb_json_kv_number", "rb_json_end_object" ];

    public RuntimeCoreDefinition Definition { get; } = new(
        "json", "JSON", "JSON file input/output, property reads, and escaped string serialization.", [], Functions,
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

    private static RuntimeLanguageBinding DefineBasicBindings() => FeatureBinding("basic", "String", "Double", "Integer");
    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding("c", "const char *", "double", "int");
    private static RuntimeLanguageBinding DefinePascalBindings() => FeatureBinding("pascal", "String", "Real", "Integer");
    private static RuntimeLanguageBinding DefinePlmBindings() => FeatureBinding("plm-bounded", "String", "Double", "Integer");
    private static RuntimeLanguageBinding DefineModula2Bindings() => FeatureBinding("modula-2-bounded", "ARRAY OF CHAR", "REAL", "INTEGER");
    private static RuntimeLanguageBinding DefineRatforBindings() => FeatureBinding("ratfor-c11", "String", "Double", "Integer");
    private static RuntimeLanguageBinding DefineAwkBindings() => FeatureBinding("awk-bounded", "String", "Double", "Integer");

    private static RuntimeLanguageBinding FeatureBinding(string languageId, string text, string real, string integer)
    {
        RuntimeLanguageParameter Parameter(string name, string type) => new(name, type);
        RuntimeLanguageMember Map(string name, RuntimeLanguageMemberKind kind, RuntimeLanguageParameter[] parameters, string? result = null) =>
            new(kind, languageId == "basic" ? name.ToUpperInvariant().Replace("RB_JSON_", "JSON", StringComparison.Ordinal) : name,
                parameters, result, $"Maps to {name}.", name);
        RuntimeLanguageMember[] members =
        [
            Map("rb_json_read_file", RuntimeLanguageMemberKind.Function, [Parameter("path", text), Parameter("buffer", "char *"), Parameter("capacity", "size_t")], "Boolean"),
            Map("rb_json_write_file", RuntimeLanguageMemberKind.Function, [Parameter("path", text), Parameter("json", text)], "Boolean"),
            Map("rb_json_get_string", RuntimeLanguageMemberKind.Function, [Parameter("json", text), Parameter("key", text), Parameter("output", "char *"), Parameter("capacity", "size_t")], "Boolean"),
            Map("rb_json_get_number", RuntimeLanguageMemberKind.Function, [Parameter("json", text), Parameter("key", text), Parameter("output", real + " *")], "Boolean"),
            Map("rb_json_get_boolean", RuntimeLanguageMemberKind.Function, [Parameter("json", text), Parameter("key", text), Parameter("output", integer + " *")], "Boolean"),
            Map("rb_json_encode_string", RuntimeLanguageMemberKind.Function, [Parameter("text", text), Parameter("output", "char *"), Parameter("capacity", "size_t")], "Boolean"),
            Map("rb_json_write_string_file", RuntimeLanguageMemberKind.Function, [Parameter("path", text), Parameter("key", text), Parameter("value", text)], "Boolean"),
            Map("rb_json_load", RuntimeLanguageMemberKind.Function, [Parameter("path", text)], text),
            Map("rb_json_save", RuntimeLanguageMemberKind.Function, [Parameter("path", text), Parameter("json", text)], "Boolean"),
            Map("rb_json_get_text", RuntimeLanguageMemberKind.Function, [Parameter("json", text), Parameter("key", text)], text),
            Map("rb_json_encode", RuntimeLanguageMemberKind.Function, [Parameter("text", text)], text),
            Map("rb_json_get_string_path", RuntimeLanguageMemberKind.Function, [Parameter("json", text), Parameter("path", text)], text),
            Map("rb_json_get_number_path", RuntimeLanguageMemberKind.Function, [Parameter("json", text), Parameter("path", text)], real),
            Map("rb_json_begin_object", RuntimeLanguageMemberKind.Function, [], "Boolean"),
            Map("rb_json_kv_string", RuntimeLanguageMemberKind.Function, [Parameter("key", text), Parameter("value", text)], "Boolean"),
            Map("rb_json_kv_number", RuntimeLanguageMemberKind.Function, [Parameter("key", text), Parameter("value", real)], "Boolean"),
            Map("rb_json_end_object", RuntimeLanguageMemberKind.Function, [], "Boolean")
        ];
        return new(languageId, [new(text, "char *"), new(real, "double"), new("Boolean", "int")], members);
    }

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <ctype.h>
        #include <errno.h>
        #include <math.h>
        #include <stddef.h>
        #include <stdint.h>
        #include <stdio.h>
        #include <stdlib.h>
        #include <string.h>
        static char rb_json_loaded[65536];
        static char rb_json_string_result[8192];
        static FILE *rb_json_open(const char *path, const char *mode) {
        #ifdef _MSC_VER
            FILE *file = NULL;
            return fopen_s(&file, path, mode) == 0 ? file : NULL;
        #else
            return fopen(path, mode);
        #endif
        }
        static int rb_json_read_file(const char *path, char *buffer, size_t capacity) {
            if (!path || !buffer || capacity < 2) return 0;
            FILE *file = rb_json_open(path, "rb"); if (!file) return 0;
            size_t length = fread(buffer, 1, capacity - 1, file); int complete = !ferror(file) && feof(file);
            if (!complete && length == capacity - 1) { int extra = fgetc(file); complete = extra == EOF && !ferror(file); }
            fclose(file); if (!complete) { buffer[0] = 0; return 0; }
            buffer[length] = 0; return 1;
        }
        static int rb_json_write_file(const char *path, const char *json) {
            if (!path || !json) return 0;
            FILE *file = rb_json_open(path, "wb"); if (!file) return 0;
            size_t length = strlen(json); int success = fwrite(json, 1, length, file) == length;
            if (fclose(file) != 0) success = 0;
            return success;
        }
        static int rb_json_hex_digit(char value) {
            if (value >= '0' && value <= '9') return value - '0';
            if (value >= 'a' && value <= 'f') return value - 'a' + 10;
            if (value >= 'A' && value <= 'F') return value - 'A' + 10;
            return -1;
        }
        static int rb_json_read_hex4(const char **cursor, uint32_t *value) {
            uint32_t result = 0;
            for (int i = 0; i < 4; ++i) { int digit = rb_json_hex_digit(**cursor); if (digit < 0) return 0; result = (result << 4) | (uint32_t)digit; ++*cursor; }
            *value = result; return 1;
        }
        static int rb_json_append_codepoint(uint32_t value, char *output, size_t capacity, size_t *length) {
            unsigned char encoded[4]; size_t count;
            if (value <= 0x7fu) { encoded[0] = (unsigned char)value; count = 1; }
            else if (value <= 0x7ffu) { encoded[0] = (unsigned char)(0xc0u | (value >> 6)); encoded[1] = (unsigned char)(0x80u | (value & 0x3fu)); count = 2; }
            else if (value <= 0xffffu) { encoded[0] = (unsigned char)(0xe0u | (value >> 12)); encoded[1] = (unsigned char)(0x80u | ((value >> 6) & 0x3fu)); encoded[2] = (unsigned char)(0x80u | (value & 0x3fu)); count = 3; }
            else { encoded[0] = (unsigned char)(0xf0u | (value >> 18)); encoded[1] = (unsigned char)(0x80u | ((value >> 12) & 0x3fu)); encoded[2] = (unsigned char)(0x80u | ((value >> 6) & 0x3fu)); encoded[3] = (unsigned char)(0x80u | (value & 0x3fu)); count = 4; }
            if (*length + count >= capacity) return 0;
            memcpy(output + *length, encoded, count); *length += count; return 1;
        }
        static int rb_json_decode_string(const char **cursor, char *output, size_t capacity) {
            if (!cursor || !*cursor || **cursor != '"' || !output || capacity == 0) return 0;
            ++*cursor; size_t length = 0; int valid = 1;
            while (**cursor && **cursor != '"') {
                unsigned char value = (unsigned char)*(*cursor)++;
                if (value == '\\') {
                    char escaped = *(*cursor)++; if (!escaped) { valid = 0; break; }
                    switch (escaped) {
                        case '"': value = '"'; break; case '\\': value = '\\'; break; case '/': value = '/'; break;
                        case 'b': value = '\b'; break; case 'f': value = '\f'; break; case 'n': value = '\n'; break;
                        case 'r': value = '\r'; break; case 't': value = '\t'; break;
                        case 'u': {
                            uint32_t codepoint;
                            if (!rb_json_read_hex4(cursor, &codepoint)) { valid = 0; break; }
                            if (codepoint >= 0xd800u && codepoint <= 0xdbffu) {
                                if ((*cursor)[0] != '\\' || (*cursor)[1] != 'u') { valid = 0; break; }
                                *cursor += 2; uint32_t low;
                                if (!rb_json_read_hex4(cursor, &low) || low < 0xdc00u || low > 0xdfffu) { valid = 0; break; }
                                codepoint = 0x10000u + ((codepoint - 0xd800u) << 10) + (low - 0xdc00u);
                            } else if (codepoint >= 0xdc00u && codepoint <= 0xdfffu) { valid = 0; break; }
                            if (!rb_json_append_codepoint(codepoint, output, capacity, &length)) valid = 0;
                            continue;
                        }
                        default: valid = 0; break;
                    }
                } else if (value < 0x20u) valid = 0;
                if (length + 1 < capacity) output[length++] = (char)value; else valid = 0;
            }
            if (**cursor != '"') valid = 0; else ++*cursor;
            output[length] = 0; return valid;
        }
        static const char *rb_json_skip_space(const char *cursor) { while (*cursor && isspace((unsigned char)*cursor)) ++cursor; return cursor; }
        static const char *rb_json_skip_value(const char *cursor) {
            cursor = rb_json_skip_space(cursor);
            if (*cursor == '"') { ++cursor; while (*cursor) { if (*cursor++ == '\\' && *cursor) ++cursor; else if (cursor[-1] == '"') break; } return cursor; }
            if (*cursor == '{' || *cursor == '[') {
                int depth = 0; int quoted = 0;
                do { char ch = *cursor++; if (quoted) { if (ch == '\\' && *cursor) ++cursor; else if (ch == '"') quoted = 0; }
                    else if (ch == '"') quoted = 1; else if (ch == '{' || ch == '[') ++depth; else if (ch == '}' || ch == ']') --depth;
                } while (*cursor && depth > 0);
                return cursor;
            }
            while (*cursor && *cursor != ',' && *cursor != '}' && *cursor != ']' && !isspace((unsigned char)*cursor)) ++cursor;
            return cursor;
        }
        static const char *rb_json_find_value(const char *json, const char *key) {
            if (!json || !key) return NULL;
            const char *cursor = rb_json_skip_space(json); if (*cursor++ != '{') return NULL;
            char name[512];
            for (;;) {
                cursor = rb_json_skip_space(cursor); if (*cursor == '}') return NULL;
                if (!rb_json_decode_string(&cursor, name, sizeof name)) return NULL;
                cursor = rb_json_skip_space(cursor); if (*cursor++ != ':') return NULL;
                cursor = rb_json_skip_space(cursor); if (strcmp(name, key) == 0) return cursor;
                cursor = rb_json_skip_value(cursor); cursor = rb_json_skip_space(cursor);
                if (*cursor == ',') { ++cursor; continue; }
                return NULL;
            }
        }
        static int rb_json_get_string(const char *json, const char *key, char *output, size_t capacity) {
            const char *value = rb_json_find_value(json, key); return value && rb_json_decode_string(&value, output, capacity);
        }
        static const char *rb_json_number_end(const char *cursor) {
            const char *start = cursor; if (*cursor == '-') ++cursor;
            if (*cursor == '0') ++cursor;
            else if (*cursor >= '1' && *cursor <= '9') { do { ++cursor; } while (*cursor >= '0' && *cursor <= '9'); }
            else return NULL;
            if (*cursor == '.') { ++cursor; if (*cursor < '0' || *cursor > '9') return NULL; do { ++cursor; } while (*cursor >= '0' && *cursor <= '9'); }
            if (*cursor == 'e' || *cursor == 'E') { ++cursor; if (*cursor == '+' || *cursor == '-') ++cursor; if (*cursor < '0' || *cursor > '9') return NULL; do { ++cursor; } while (*cursor >= '0' && *cursor <= '9'); }
            return cursor == start ? NULL : cursor;
        }
        static int rb_json_get_number(const char *json, const char *key, double *output) {
            const char *value = rb_json_find_value(json, key); if (!value || !output) return 0;
            const char *numberEnd = rb_json_number_end(value); if (!numberEnd) return 0;
            const char *after = rb_json_skip_space(numberEnd); if (*after != ',' && *after != '}' && *after != '\0') return 0;
            errno = 0; char *end = NULL; double parsed = strtod(value, &end);
            if (end != numberEnd || errno == ERANGE) return 0;
            *output = parsed; return 1;
        }
        static const char *rb_json_find_path_value(const char *json, const char *path) {
            if (!json || !path || !*path) return NULL;
            const char *segment = path;
            if (segment[0] == '$' && segment[1] == '.') segment += 2;
            const char *value = json;
            for (;;) {
                const char *separator = strchr(segment, '.');
                size_t length = separator ? (size_t)(separator - segment) : strlen(segment);
                char key[512];
                if (length == 0u || length >= sizeof key) return NULL;
                memcpy(key, segment, length); key[length] = 0;
                value = rb_json_find_value(value, key);
                if (!value || !separator) return value;
                segment = separator + 1;
            }
        }
        static const char *rb_json_get_string_path(const char *json, const char *path) {
            const char *value = rb_json_find_path_value(json, path);
            return value && rb_json_decode_string(&value, rb_json_string_result, sizeof rb_json_string_result) ? rb_json_string_result : "";
        }
        static double rb_json_get_number_path(const char *json, const char *path) {
            const char *value = rb_json_find_path_value(json, path);
            if (!value) return NAN;
            const char *end = rb_json_number_end(value);
            if (!end || (*rb_json_skip_space(end) != ',' && *rb_json_skip_space(end) != '}' && *rb_json_skip_space(end) != '\0')) return NAN;
            errno = 0; char *parsedEnd = NULL; double result = strtod(value, &parsedEnd);
            return parsedEnd == end && errno != ERANGE ? result : NAN;
        }
        static int rb_json_get_boolean(const char *json, const char *key, int *output) {
            const char *value = rb_json_find_value(json, key); if (!value || !output) return 0;
            size_t length = strncmp(value, "true", 4) == 0 ? 4u : strncmp(value, "false", 5) == 0 ? 5u : 0u;
            if (length == 0u) return 0;
            const char *end = rb_json_skip_space(value + length);
            if (*end != ',' && *end != '}' && *end != '\0') return 0;
            *output = length == 4u; return 1;
        }
        static int rb_json_encode_string(const char *text, char *output, size_t capacity) {
            if (!text || !output || capacity < 3) return 0;
            size_t used = 0; output[used++] = '"';
            for (const unsigned char *cursor = (const unsigned char *)text; *cursor; ++cursor) {
                const char *escape = NULL; char shortEscape[2] = {0, 0};
                switch (*cursor) {
                    case '"': escape = "\\\""; break; case '\\': escape = "\\\\"; break;
                    case '\b': escape = "\\b"; break; case '\f': escape = "\\f"; break;
                    case '\n': escape = "\\n"; break; case '\r': escape = "\\r"; break; case '\t': escape = "\\t"; break;
                    default: if (*cursor < 0x20u) { static const char digits[] = "0123456789abcdef"; if (used + 6 >= capacity) return 0; output[used++] = '\\'; output[used++] = 'u'; output[used++] = '0'; output[used++] = '0'; output[used++] = digits[*cursor >> 4]; output[used++] = digits[*cursor & 15u]; continue; } shortEscape[0] = (char)*cursor; escape = shortEscape; break;
                }
                size_t length = strlen(escape); if (used + length >= capacity) return 0; memcpy(output + used, escape, length); used += length;
            }
            if (used + 2 > capacity) return 0; output[used++] = '"'; output[used] = 0; return 1;
        }
        static int rb_json_write_string_file(const char *path, const char *key, const char *value) {
            if (!path || !key || !value) return 0;
            char escapedKey[2048], escapedValue[8192];
            if (!rb_json_encode_string(key, escapedKey, sizeof escapedKey) || !rb_json_encode_string(value, escapedValue, sizeof escapedValue)) return 0;
            FILE *file = rb_json_open(path, "wb"); if (!file) return 0;
            int success = fprintf(file, "{%s:%s}\n", escapedKey, escapedValue) >= 0;
            if (fclose(file) != 0) success = 0;
            return success;
        }
        static int rb_json_writer_active;
        static int rb_json_writer_first;
        static int rb_json_begin_object(void) {
            if (rb_json_writer_active || fputc('{', stdout) == EOF) return 0;
            rb_json_writer_active = 1; rb_json_writer_first = 1; fflush(stdout); return 1;
        }
        static int rb_json_kv_string(const char *key, const char *value) {
            if (!rb_json_writer_active || !key || !value) return 0;
            char escapedKey[2048], escapedValue[8192];
            if (!rb_json_encode_string(key, escapedKey, sizeof escapedKey) || !rb_json_encode_string(value, escapedValue, sizeof escapedValue)) return 0;
            int success = fprintf(stdout, "%s%s:%s", rb_json_writer_first ? "" : ",", escapedKey, escapedValue) >= 0;
            if (success) { rb_json_writer_first = 0; fflush(stdout); }
            return success;
        }
        static int rb_json_kv_number(const char *key, double value) {
            if (!rb_json_writer_active || !key || !isfinite(value)) return 0;
            char escapedKey[2048];
            if (!rb_json_encode_string(key, escapedKey, sizeof escapedKey)) return 0;
            int success = fprintf(stdout, "%s%s:%.17g", rb_json_writer_first ? "" : ",", escapedKey, value) >= 0;
            if (success) { rb_json_writer_first = 0; fflush(stdout); }
            return success;
        }
        static int rb_json_end_object(void) {
            if (!rb_json_writer_active) return 0;
            int success = fputs("}\n", stdout) >= 0;
            rb_json_writer_active = 0; fflush(stdout); return success;
        }
        static const char *rb_json_load(const char *path) { return rb_json_read_file(path, rb_json_loaded, sizeof rb_json_loaded) ? rb_json_loaded : ""; }
        static int rb_json_save(const char *path, const char *json) { return rb_json_write_file(path, json); }
        static const char *rb_json_get_text(const char *json, const char *key) { return rb_json_get_string(json, key, rb_json_string_result, sizeof rb_json_string_result) ? rb_json_string_result : ""; }
        static const char *rb_json_encode(const char *text) { return rb_json_encode_string(text, rb_json_string_result, sizeof rb_json_string_result) ? rb_json_string_result : ""; }
        #define RB_JSON_STRING_PICK(_1,_2,_3,_4,NAME,...) NAME
        #define rb_json_get_string(...) RB_JSON_STRING_PICK(__VA_ARGS__, rb_json_get_string, rb_json_get_string_bad_arity, rb_json_get_string_path)(__VA_ARGS__)
        #define RB_JSON_NUMBER_PICK(_1,_2,_3,NAME,...) NAME
        #define rb_json_get_number(...) RB_JSON_NUMBER_PICK(__VA_ARGS__, rb_json_get_number, rb_json_get_number_path)(__VA_ARGS__)
        """;
}
