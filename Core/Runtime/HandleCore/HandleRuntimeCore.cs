namespace RuntimeCore.Handle;

public sealed class HandleRuntimeCore : IRuntimeCore
{
    private static readonly string[] Functions = [
        "rb_handle_create", "rb_handle_count", "rb_handle_clear", "rb_handle_destroy",
        "rb_handle_set_ss", "rb_handle_set_si", "rb_handle_set_is", "rb_handle_set_ii",
        "rb_handle_get_ss", "rb_handle_get_si", "rb_handle_get_is", "rb_handle_get_ii",
        "rb_handle_get_ss_copy", "rb_handle_get_is_copy",
        "rb_handle_delete_string", "rb_handle_delete_integer", "rb_handle_has_string", "rb_handle_has_integer"
    ];

    private static readonly string[] StringLanguages = [
        "basic", "c", "pascal", "cobol", "modula-2-bounded", "ratfor-c11",
        "awk-bounded", "tcl-procedural-c11", "rexx-procedural-c11", "lua-procedural-c11", "javascript-procedural-c11"
    ];

    private static readonly string[] IntegerLanguages = [
        "plm-bounded", "portable-b", "sql-c11-bounded", "compact-forth-79", "lisp-integer-subset",
        "algol60-bounded", "small-bcpl-block", "fortran77-bounded"
    ];
    private static readonly string[] IntegerFunctions = [Functions[0], Functions[1], Functions[2], Functions[3], Functions[7], Functions[11], Functions[15], Functions[17]];
    private static readonly string[] StringFunctions = Functions.Except([Functions[12], Functions[13]], StringComparer.Ordinal).ToArray();
    private static readonly string[] CobolFunctions = StringFunctions.Except([Functions[8], Functions[10]], StringComparer.Ordinal)
        .Concat([Functions[12], Functions[13]]).ToArray();

    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        StringLanguages.Concat(IntegerLanguages).ToDictionary(language => language,
            language => (Func<RuntimeLanguageBinding>)(() => DefineBindings(language)), StringComparer.OrdinalIgnoreCase);

    public RuntimeCoreDefinition Definition { get; } = new(
        "handle", "Handle", "Typed integer handles for bounded key/value records, with string and integer key/value combinations.", [], Functions,
        SupportedLanguageIds: StringLanguages.Concat(IntegerLanguages).ToArray())
    {
        ApiFunctionsByLanguage = StringLanguages.Concat(IntegerLanguages).ToDictionary(language => language,
            language => (IReadOnlyList<string>)(language.Equals("c", StringComparison.OrdinalIgnoreCase) ? Functions
                : language.Equals("cobol", StringComparison.OrdinalIgnoreCase) ? CobolFunctions
                : StringLanguages.Contains(language, StringComparer.OrdinalIgnoreCase) ? StringFunctions
                : IntegerFunctions),
            StringComparer.OrdinalIgnoreCase)
    };

    private static RuntimeLanguageBinding DefineBindings(string language)
    {
        bool strings = StringLanguages.Contains(language, StringComparer.OrdinalIgnoreCase);
        bool cobol = language.Equals("cobol", StringComparison.OrdinalIgnoreCase);
        bool c = language.Equals("c", StringComparison.OrdinalIgnoreCase);
        string number = c ? "int" : language switch
        {
            "basic" => "Double",
            "pascal" => "Integer",
            "cobol" => "INTEGER",
            "plm-bounded" => "INTEGER",
            "modula-2-bounded" => "INTEGER",
            "ratfor-c11" => "int",
            "awk-bounded" => "Number",
            _ => "Integer"
        };
        string text = c ? "const char *" : language switch
        {
            "basic" or "pascal" => "String",
            "cobol" => "STRING",
            "plm-bounded" => "BYTE[]",
            "modula-2-bounded" => "ARRAY OF CHAR",
            "ratfor-c11" or "awk-bounded" or "tcl-procedural-c11" or "rexx-procedural-c11" or "lua-procedural-c11" or "javascript-procedural-c11" => "String",
            _ => ""
        };
        string[] names = language switch
        {
            "basic" => ["HANDLE_CREATE", "HANDLE_COUNT", "HANDLE_CLEAR", "HANDLE_DESTROY", "HANDLE_SET_SS", "HANDLE_SET_SI", "HANDLE_SET_IS", "HANDLE_SET_II", "HANDLE_GET_SS$", "HANDLE_GET_SI", "HANDLE_GET_IS$", "HANDLE_GET_II", "HANDLE_GET_SS_COPY", "HANDLE_GET_IS_COPY", "HANDLE_DELETE_STRING", "HANDLE_DELETE_INTEGER", "HANDLE_HAS_STRING", "HANDLE_HAS_INTEGER"],
            "pascal" => ["HandleCreate", "HandleCount", "HandleClear", "HandleDestroy", "HandleSetStringString", "HandleSetStringInteger", "HandleSetIntegerString", "HandleSetIntegerInteger", "HandleGetStringString", "HandleGetStringInteger", "HandleGetIntegerString", "HandleGetIntegerInteger", "HandleGetStringStringCopy", "HandleGetIntegerStringCopy", "HandleDeleteStringKey", "HandleDeleteIntegerKey", "HandleHasStringKey", "HandleHasIntegerKey"],
            "cobol" => ["HANDLE-CREATE", "HANDLE-COUNT", "HANDLE-CLEAR", "HANDLE-DESTROY", "HANDLE-SET-SS", "HANDLE-SET-SI", "HANDLE-SET-IS", "HANDLE-SET-II", "HANDLE-GET-SS", "HANDLE-GET-SI", "HANDLE-GET-IS", "HANDLE-GET-II", "HANDLE-GET-SS-COPY", "HANDLE-GET-IS-COPY", "HANDLE-DELETE-STRING", "HANDLE-DELETE-INTEGER", "HANDLE-HAS-STRING", "HANDLE-HAS-INTEGER"],
            "c" => Functions,
            _ => ["HANDLE_CREATE", "HANDLE_COUNT", "HANDLE_CLEAR", "HANDLE_DESTROY", "HANDLE_SET_SS", "HANDLE_SET_SI", "HANDLE_SET_IS", "HANDLE_SET_II", "HANDLE_GET_SS", "HANDLE_GET_SI", "HANDLE_GET_IS", "HANDLE_GET_II", "HANDLE_GET_SS_COPY", "HANDLE_GET_IS_COPY", "HANDLE_DELETE_STRING", "HANDLE_DELETE_INTEGER", "HANDLE_HAS_STRING", "HANDLE_HAS_INTEGER"]
        };

        RuntimeLanguageMember Function(int index, int arity, string returnType, string description, params string[] parameterTypes) =>
            new(RuntimeLanguageMemberKind.Function, names[index], Enumerable.Range(0, arity)
                .Select(parameter => new RuntimeLanguageParameter($"arg{parameter + 1}", parameterTypes.ElementAtOrDefault(parameter) ?? number)).ToArray(),
                returnType, description, Functions[index]);

        var members = new List<RuntimeLanguageMember>
        {
            Function(0, 1, number, "Create a typed key/value handle; returns zero when no handle slot is available.", number),
            Function(1, 1, number, "Return the number of records in a valid handle.", number),
            Function(2, 1, number, "Remove every record from a valid handle.", number),
            Function(3, 1, number, "Release a valid handle.", number),
            Function(7, 3, number, "Insert or replace an integer/integer record.", number, number, number),
            Function(11, 2, number, "Read an integer value by integer key; use HandleHasIntegerKey to distinguish a missing key from value zero.", number, number),
            Function(15, 2, number, "Delete a record by integer key.", number, number),
            Function(17, 2, number, "Return nonzero if an integer key exists.", number, number)
        };
        if (strings)
        {
            members.AddRange([
                Function(4, 3, number, "Insert or replace a string/string record.", number, text, text),
                Function(5, 3, number, "Insert or replace a string/integer record.", number, text, number),
                Function(6, 3, number, "Insert or replace an integer/string record.", number, number, text),
                (cobol
                    ? Function(8, 4, number, "Copy a string/string value into a COBOL output buffer; arguments are handle, key, buffer, capacity.", number, text, text, number) with { GeneratedCName = Functions[12] }
                    : Function(8, 2, text, "Read a string value by string key; returns an empty string when absent. Check HandleHasStringKey to distinguish an empty value.", number, text)),
                Function(9, 2, number, "Read an integer value by string key; use HandleHasStringKey to distinguish a missing key from value zero.", number, text),
                (cobol
                    ? Function(10, 4, number, "Copy an integer/string value into a COBOL output buffer; arguments are handle, key, buffer, capacity.", number, number, text, number) with { GeneratedCName = Functions[13] }
                    : Function(10, 2, text, "Read a string value by integer key; returns an empty string when absent. Check HandleHasIntegerKey to distinguish an empty value.", number, number)),
                Function(14, 2, number, "Delete a record by string key.", number, text),
                Function(16, 2, number, "Return nonzero if a string key exists.", number, text)
            ]);
        }
        if (c)
        {
            members.AddRange([
                Function(12, 4, number, "Copy a string/string value into a caller-provided output buffer.", number, text, c ? "char *" : text, c ? "size_t" : number),
                Function(13, 4, number, "Copy an integer/string value into a caller-provided output buffer.", number, number, c ? "char *" : text, c ? "size_t" : number)
            ]);
        }
        if (strings)
        {
            members.AddRange([
                new(RuntimeLanguageMemberKind.Constant, c ? "RB_HANDLE_STRING_STRING" : language == "cobol" ? "HANDLE-STRING-STRING" : "HANDLE_STRING_STRING", [], number, "String key and string value type code (1)."),
                new(RuntimeLanguageMemberKind.Constant, c ? "RB_HANDLE_STRING_INTEGER" : language == "cobol" ? "HANDLE-STRING-INTEGER" : "HANDLE_STRING_INTEGER", [], number, "String key and integer value type code (2)."),
                new(RuntimeLanguageMemberKind.Constant, c ? "RB_HANDLE_INTEGER_STRING" : language == "cobol" ? "HANDLE-INTEGER-STRING" : "HANDLE_INTEGER_STRING", [], number, "Integer key and string value type code (3).")
            ]);
        }
        members.Add(new(RuntimeLanguageMemberKind.Constant,
            c ? "RB_HANDLE_INTEGER_INTEGER" : language == "cobol" ? "HANDLE-INTEGER-INTEGER" : "HANDLE_INTEGER_INTEGER",
            [], number, "Integer key and integer value type code (4)."));
        var types = new[] { new RuntimeLanguageType("Handle", "int", "Opaque positive integer handle.") };
        return new RuntimeLanguageBinding(language, types, members);
    }

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <limits.h>
        #include <stddef.h>
        #include <string.h>
        #define RB_HANDLE_STRING_STRING 1
        #define RB_HANDLE_STRING_INTEGER 2
        #define RB_HANDLE_INTEGER_STRING 3
        #define RB_HANDLE_INTEGER_INTEGER 4
        #define HANDLE_STRING_STRING RB_HANDLE_STRING_STRING
        #define HANDLE_STRING_INTEGER RB_HANDLE_STRING_INTEGER
        #define HANDLE_INTEGER_STRING RB_HANDLE_INTEGER_STRING
        #define HANDLE_INTEGER_INTEGER RB_HANDLE_INTEGER_INTEGER
        #define HANDLE_CREATE rb_handle_create
        #define HANDLE_COUNT rb_handle_count
        #define HANDLE_CLEAR rb_handle_clear
        #define HANDLE_DESTROY rb_handle_destroy
        #define HANDLE_SET_SS rb_handle_set_ss
        #define HANDLE_SET_SI rb_handle_set_si
        #define HANDLE_SET_IS rb_handle_set_is
        #define HANDLE_SET_II rb_handle_set_ii
        #define HANDLE_GET_SS rb_handle_get_ss
        #define HANDLE_GET_SI rb_handle_get_si
        #define HANDLE_GET_IS rb_handle_get_is
        #define HANDLE_GET_II rb_handle_get_ii
        #define HANDLE_DELETE_STRING rb_handle_delete_string
        #define HANDLE_DELETE_INTEGER rb_handle_delete_integer
        #define HANDLE_HAS_STRING rb_handle_has_string
        #define HANDLE_HAS_INTEGER rb_handle_has_integer
        #define RB_HANDLE_MAX_HANDLES 32
        #define RB_HANDLE_MAX_RECORDS 256
        #define RB_HANDLE_STRING_CAPACITY 256
        typedef struct { int key_integer; int value_integer; char key_string[RB_HANDLE_STRING_CAPACITY]; char value_string[RB_HANDLE_STRING_CAPACITY]; } rb_handle_record;
        typedef struct { int active; int id; int type; int count; rb_handle_record records[RB_HANDLE_MAX_RECORDS]; } rb_handle_state;
        static rb_handle_state rb_handle_states[RB_HANDLE_MAX_HANDLES];
        static int rb_handle_next_id = 1;
        static int rb_handle_lookup(int handle) {
            if (handle <= 0) return -1;
            for (int i = 0; i < RB_HANDLE_MAX_HANDLES; ++i)
                if (rb_handle_states[i].active && rb_handle_states[i].id == handle) return i;
            return -1;
        }
        static int rb_handle_type_valid(int type) { return type >= RB_HANDLE_STRING_STRING && type <= RB_HANDLE_INTEGER_INTEGER; }
        static int rb_handle_key_index(int slot, const char *key) {
            if (!key) return -1;
            for (int i = 0; i < rb_handle_states[slot].count; ++i)
                if (!strcmp(rb_handle_states[slot].records[i].key_string, key)) return i;
            return -1;
        }
        static int rb_handle_integer_key_index(int slot, int key) {
            for (int i = 0; i < rb_handle_states[slot].count; ++i)
                if (rb_handle_states[slot].records[i].key_integer == key) return i;
            return -1;
        }
        static int rb_handle_create(int type) {
            if (!rb_handle_type_valid(type)) return 0;
            int slot = -1;
            for (int i = 0; i < RB_HANDLE_MAX_HANDLES; ++i) if (!rb_handle_states[i].active) { slot = i; break; }
            if (slot < 0) return 0;
            int id = rb_handle_next_id;
            for (int attempts = 0; attempts <= RB_HANDLE_MAX_HANDLES; ++attempts) {
                if (id <= 0 || id == INT_MAX) id = 1;
                if (rb_handle_lookup(id) < 0) break;
                ++id;
            }
            if (rb_handle_lookup(id) >= 0) return 0;
            rb_handle_next_id = id + 1;
            rb_handle_states[slot].active = 1;
            rb_handle_states[slot].id = id;
            rb_handle_states[slot].type = type;
            rb_handle_states[slot].count = 0;
            return id;
        }
        static int rb_handle_count(int handle) { int slot = rb_handle_lookup(handle); return slot < 0 ? 0 : rb_handle_states[slot].count; }
        static int rb_handle_clear(int handle) { int slot = rb_handle_lookup(handle); if (slot < 0) return 0; rb_handle_states[slot].count = 0; return 1; }
        static int rb_handle_destroy(int handle) { int slot = rb_handle_lookup(handle); if (slot < 0) return 0; rb_handle_states[slot].active = 0; rb_handle_states[slot].count = 0; return 1; }
        static int rb_handle_set_ss(int handle, const char *key, const char *value) {
            int slot = rb_handle_lookup(handle); if (slot < 0 || rb_handle_states[slot].type != RB_HANDLE_STRING_STRING || !key || !value || strlen(key) >= RB_HANDLE_STRING_CAPACITY || strlen(value) >= RB_HANDLE_STRING_CAPACITY) return 0;
            int index = rb_handle_key_index(slot, key); if (index < 0) { if (rb_handle_states[slot].count >= RB_HANDLE_MAX_RECORDS) return 0; index = rb_handle_states[slot].count++; }
            memmove(rb_handle_states[slot].records[index].key_string, key, strlen(key) + 1); memmove(rb_handle_states[slot].records[index].value_string, value, strlen(value) + 1); return 1;
        }
        static int rb_handle_set_si(int handle, const char *key, int value) {
            int slot = rb_handle_lookup(handle); if (slot < 0 || rb_handle_states[slot].type != RB_HANDLE_STRING_INTEGER || !key || strlen(key) >= RB_HANDLE_STRING_CAPACITY) return 0;
            int index = rb_handle_key_index(slot, key); if (index < 0) { if (rb_handle_states[slot].count >= RB_HANDLE_MAX_RECORDS) return 0; index = rb_handle_states[slot].count++; }
            memmove(rb_handle_states[slot].records[index].key_string, key, strlen(key) + 1); rb_handle_states[slot].records[index].value_integer = value; return 1;
        }
        static int rb_handle_set_is(int handle, int key, const char *value) {
            int slot = rb_handle_lookup(handle); if (slot < 0 || rb_handle_states[slot].type != RB_HANDLE_INTEGER_STRING || !value || strlen(value) >= RB_HANDLE_STRING_CAPACITY) return 0;
            int index = rb_handle_integer_key_index(slot, key); if (index < 0) { if (rb_handle_states[slot].count >= RB_HANDLE_MAX_RECORDS) return 0; index = rb_handle_states[slot].count++; }
            rb_handle_states[slot].records[index].key_integer = key; memmove(rb_handle_states[slot].records[index].value_string, value, strlen(value) + 1); return 1;
        }
        static int rb_handle_set_ii(int handle, int key, int value) {
            int slot = rb_handle_lookup(handle); if (slot < 0 || rb_handle_states[slot].type != RB_HANDLE_INTEGER_INTEGER) return 0;
            int index = rb_handle_integer_key_index(slot, key); if (index < 0) { if (rb_handle_states[slot].count >= RB_HANDLE_MAX_RECORDS) return 0; index = rb_handle_states[slot].count++; }
            rb_handle_states[slot].records[index].key_integer = key; rb_handle_states[slot].records[index].value_integer = value; return 1;
        }
        static const char *rb_handle_get_ss(int handle, const char *key) {
            int slot = rb_handle_lookup(handle); if (slot < 0 || rb_handle_states[slot].type != RB_HANDLE_STRING_STRING) return "";
            int index = rb_handle_key_index(slot, key); return index < 0 ? "" : rb_handle_states[slot].records[index].value_string;
        }
        static int rb_handle_get_si(int handle, const char *key) {
            int slot = rb_handle_lookup(handle); if (slot < 0 || rb_handle_states[slot].type != RB_HANDLE_STRING_INTEGER) return 0;
            int index = rb_handle_key_index(slot, key); return index < 0 ? 0 : rb_handle_states[slot].records[index].value_integer;
        }
        static const char *rb_handle_get_is(int handle, int key) {
            int slot = rb_handle_lookup(handle); if (slot < 0 || rb_handle_states[slot].type != RB_HANDLE_INTEGER_STRING) return "";
            int index = rb_handle_integer_key_index(slot, key); return index < 0 ? "" : rb_handle_states[slot].records[index].value_string;
        }
        static int rb_handle_get_ii(int handle, int key) {
            int slot = rb_handle_lookup(handle); if (slot < 0 || rb_handle_states[slot].type != RB_HANDLE_INTEGER_INTEGER) return 0;
            int index = rb_handle_integer_key_index(slot, key); return index < 0 ? 0 : rb_handle_states[slot].records[index].value_integer;
        }
        static int rb_handle_get_ss_copy(int handle, const char *key, char *output, size_t capacity) {
            if (!output || capacity == 0) return 0; const char *value = rb_handle_get_ss(handle, key); size_t length = strlen(value);
            if (length >= capacity) { output[0] = 0; return 0; } memcpy(output, value, length + 1); return rb_handle_has_string(handle, key);
        }
        static int rb_handle_get_is_copy(int handle, int key, char *output, size_t capacity) {
            if (!output || capacity == 0) return 0; const char *value = rb_handle_get_is(handle, key); size_t length = strlen(value);
            if (length >= capacity) { output[0] = 0; return 0; } memcpy(output, value, length + 1); return rb_handle_has_integer(handle, key);
        }
        static int rb_handle_delete_string(int handle, const char *key) {
            int slot = rb_handle_lookup(handle); if (slot < 0 || (rb_handle_states[slot].type != RB_HANDLE_STRING_STRING && rb_handle_states[slot].type != RB_HANDLE_STRING_INTEGER)) return 0;
            int index = rb_handle_key_index(slot, key); if (index < 0) return 0; for (int i = index + 1; i < rb_handle_states[slot].count; ++i) rb_handle_states[slot].records[i - 1] = rb_handle_states[slot].records[i]; --rb_handle_states[slot].count; return 1;
        }
        static int rb_handle_delete_integer(int handle, int key) {
            int slot = rb_handle_lookup(handle); if (slot < 0 || (rb_handle_states[slot].type != RB_HANDLE_INTEGER_STRING && rb_handle_states[slot].type != RB_HANDLE_INTEGER_INTEGER)) return 0;
            int index = rb_handle_integer_key_index(slot, key); if (index < 0) return 0; for (int i = index + 1; i < rb_handle_states[slot].count; ++i) rb_handle_states[slot].records[i - 1] = rb_handle_states[slot].records[i]; --rb_handle_states[slot].count; return 1;
        }
        static int rb_handle_has_string(int handle, const char *key) {
            int slot = rb_handle_lookup(handle); return slot >= 0 && (rb_handle_states[slot].type == RB_HANDLE_STRING_STRING || rb_handle_states[slot].type == RB_HANDLE_STRING_INTEGER) && rb_handle_key_index(slot, key) >= 0;
        }
        static int rb_handle_has_integer(int handle, int key) {
            int slot = rb_handle_lookup(handle); return slot >= 0 && (rb_handle_states[slot].type == RB_HANDLE_INTEGER_STRING || rb_handle_states[slot].type == RB_HANDLE_INTEGER_INTEGER) && rb_handle_integer_key_index(slot, key) >= 0;
        }
        """;
}
