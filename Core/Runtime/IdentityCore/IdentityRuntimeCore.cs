namespace RuntimeCore.Identity;

public sealed class IdentityRuntimeCore : IRuntimeCore
{
    private static readonly string[] Functions = ["rb_identity_uuid4", "rb_identity_uuid_valid", "rb_identity_uuid_text"];

    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = () => DefineBindings("basic", ["UUID$", "UUIDVALID"], "String", "Boolean"),
            ["c"] = () => DefineBindings("c", ["rb_identity_uuid_text", "rb_identity_uuid_valid"], "const char *", "int"),
            ["pascal"] = () => DefineBindings("pascal", ["UUID", "UUIDValid"], "String", "Boolean")
        };

    public RuntimeCoreDefinition Definition { get; } = new(
        "identity", "Identity", "Create and validate standard UUID identifiers.", [], Functions,
        SupportedLanguageIds: ["basic", "c", "pascal"],
        ApiFunctionsByLanguage: new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = [Functions[2], Functions[1]],
            ["c"] = [Functions[2], Functions[1]],
            ["pascal"] = [Functions[2], Functions[1]]
        });

    private static RuntimeLanguageBinding DefineBindings(string languageId, string[] names, string text, string boolean)
    {
        bool c = languageId == "c";
        return new RuntimeLanguageBinding(languageId, [], [
            new(RuntimeLanguageMemberKind.Function, names[0], [], text,
                "Create a random version 4 UUID in lowercase canonical form, such as 550e8400-e29b-41d4-a716-446655440000. Returns an empty string if secure system randomness is unavailable.",
                c ? Functions[2] : Functions[2]),
            new(RuntimeLanguageMemberKind.Function, names[1], [new("value", text)], boolean,
                "Return true when the text is a canonical UUID with hexadecimal groups in the standard 8-4-4-4-12 layout.", Functions[1])
        ]);
    }

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <stddef.h>
        #include <limits.h>
        #include <stdio.h>
        #include <string.h>
        #if defined(_WIN32)
        #include <windows.h>
        #include <bcrypt.h>
        #else
        #include <stdio.h>
        #endif
        static int rb_identity_random_bytes(unsigned char *bytes, size_t count) {
            if (!bytes) return 0;
        #if defined(_WIN32)
            return count <= ULONG_MAX && BCryptGenRandom(NULL, bytes, (ULONG)count, BCRYPT_USE_SYSTEM_PREFERRED_RNG) == 0;
        #else
            FILE *source = fopen("/dev/urandom", "rb");
            if (!source) return 0;
            size_t read = fread(bytes, 1, count, source);
            int succeeded = read == count && fclose(source) == 0;
            if (read != count) fclose(source);
            return succeeded;
        #endif
        }
        static int rb_identity_uuid4(char *output, size_t capacity) {
            static const char digits[] = "0123456789abcdef";
            if (!output || capacity < 37u) return 0;
            unsigned char bytes[16];
            if (!rb_identity_random_bytes(bytes, sizeof bytes)) { output[0] = 0; return 0; }
            bytes[6] = (unsigned char)((bytes[6] & 0x0fu) | 0x40u);
            bytes[8] = (unsigned char)((bytes[8] & 0x3fu) | 0x80u);
            size_t cursor = 0;
            for (size_t i = 0; i < sizeof bytes; ++i) {
                if (i == 4u || i == 6u || i == 8u || i == 10u) output[cursor++] = '-';
                output[cursor++] = digits[bytes[i] >> 4];
                output[cursor++] = digits[bytes[i] & 15u];
            }
            output[cursor] = 0;
            return 1;
        }
        static int rb_identity_uuid_valid(const char *value) {
            if (!value || strlen(value) != 36u) return 0;
            for (size_t i = 0; i < 36u; ++i) {
                if (i == 8u || i == 13u || i == 18u || i == 23u) { if (value[i] != '-') return 0; }
                else if (!((value[i] >= '0' && value[i] <= '9') || (value[i] >= 'a' && value[i] <= 'f') || (value[i] >= 'A' && value[i] <= 'F'))) return 0;
            }
            return 1;
        }
        static const char *rb_identity_uuid_text(void) {
            static char value[37];
            return rb_identity_uuid4(value, sizeof value) ? value : "";
        }
        """;
}
