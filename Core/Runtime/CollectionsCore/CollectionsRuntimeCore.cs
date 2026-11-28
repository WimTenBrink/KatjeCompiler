namespace RuntimeCore.Collections;

public sealed class CollectionsRuntimeCore : IRuntimeCore
{
    private static readonly string[] Functions = [
        "rb_collection_list_create", "rb_collection_list_count", "rb_collection_list_append", "rb_collection_list_get",
        "rb_collection_list_set", "rb_collection_list_remove", "rb_collection_list_clear", "rb_collection_list_destroy",
        "rb_collection_map_create", "rb_collection_map_count", "rb_collection_map_clear", "rb_collection_map_destroy",
        "rb_collection_map_set_ss", "rb_collection_map_set_si", "rb_collection_map_set_is", "rb_collection_map_set_ii",
        "rb_collection_map_get_ss", "rb_collection_map_get_si", "rb_collection_map_get_is", "rb_collection_map_get_ii",
        "rb_collection_map_has_string", "rb_collection_map_has_integer", "rb_collection_map_delete_string", "rb_collection_map_delete_integer",
        "rb_collection_array_create", "rb_collection_array_length", "rb_collection_array_get", "rb_collection_array_set", "rb_collection_array_destroy"];

    private static readonly string[] BasicNames = [
        "LISTCREATE", "LISTCOUNT", "LISTAPPEND", "LISTGET", "LISTSET", "LISTREMOVE", "LISTCLEAR", "LISTDESTROY",
        "MAPCREATE", "MAPCOUNT", "MAPCLEAR", "MAPDESTROY", "MAPSETSS", "MAPSETSI", "MAPSETIS", "MAPSETII",
        "MAPGETSS$", "MAPGETSI", "MAPGETIS$", "MAPGETII", "MAPHASSTRING", "MAPHASINTEGER", "MAPDELETESTRING", "MAPDELETEINTEGER",
        "ARRAYCREATE", "ARRAYLENGTH", "ARRAYGET", "ARRAYSET", "ARRAYDESTROY"];
    private static readonly string[] PascalNames = [
        "ListCreate", "ListCount", "ListAppend", "ListGet", "ListSet", "ListRemove", "ListClear", "ListDestroy",
        "MapCreate", "MapCount", "MapClear", "MapDestroy", "MapSetStringString", "MapSetStringInteger", "MapSetIntegerString", "MapSetIntegerInteger",
        "MapGetStringString", "MapGetStringInteger", "MapGetIntegerString", "MapGetIntegerInteger", "MapHasStringKey", "MapHasIntegerKey", "MapDeleteStringKey", "MapDeleteIntegerKey",
        "ArrayCreate", "ArrayLength", "ArrayGet", "ArraySet", "ArrayDestroy"];

    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = () => DefineBinding("basic", BasicNames, "Double", "String"),
            ["c"] = () => DefineBinding("c", Functions, "double", "const char *"),
            ["pascal"] = () => DefineBinding("pascal", PascalNames, "Double", "String")
        };

    public RuntimeCoreDefinition Definition { get; } = new(
        "collections", "Bounded collections", "Fixed-capacity numeric lists and typed key/value maps with predictable memory use.", ["handle"], Functions,
        SupportedLanguageIds: ["basic", "c", "pascal"]);

    private static RuntimeLanguageBinding DefineBinding(string languageId, IReadOnlyList<string> names, string number, string text)
    {
        bool c = languageId == "c";
        string integer = c ? "int" : "Integer";
        string boolean = c ? "int" : "Boolean";
        string[][] parameterNames = [
            ["capacity"], ["list"], ["list", "value"], ["list", "index"], ["list", "index", "value"], ["list", "index"], ["list"], ["list"],
            ["type"], ["map"], ["map"], ["map"], ["map", "key", "value"], ["map", "key", "value"], ["map", "key", "value"], ["map", "key", "value"],
            ["map", "key"], ["map", "key"], ["map", "key"], ["map", "key"], ["map", "key"], ["map", "key"], ["map", "key"], ["map", "key"],
            ["length"], ["array"], ["array", "index"], ["array", "index", "value"], ["array"]
        ];
        RuntimeLanguageMember Function(int index, string result, string description, params string[] parameters) =>
            new(RuntimeLanguageMemberKind.Function, names[index], parameters.Select((type, parameter) => new RuntimeLanguageParameter(parameterNames[index][parameter], type)).ToArray(),
                result, description, Functions[index]);
        RuntimeLanguageMember[] members = [
            Function(0, integer, "Create a numeric list with a maximum size from 1 to 256; returns zero when no slot is available.", integer),
            Function(1, integer, "Return the number of items in a valid list.", integer),
            Function(2, boolean, "Append a number when the list has room.", integer, number),
            Function(3, number, "Read the item at a zero-based position; returns zero for an invalid position.", integer, integer),
            Function(4, boolean, "Replace a number at a zero-based position.", integer, integer, number),
            Function(5, boolean, "Remove an item and shift later positions down by one.", integer, integer),
            Function(6, boolean, "Remove all items from a list without releasing its slot.", integer),
            Function(7, boolean, "Release a list slot.", integer),
            Function(8, integer, "Create a typed map; choose 1 for text-to-text, 2 for text-to-integer, 3 for integer-to-text, or 4 for integer-to-integer.", integer),
            Function(9, integer, "Return the number of key/value pairs in a valid map.", integer),
            Function(10, boolean, "Remove every pair from a map without releasing its slot.", integer),
            Function(11, boolean, "Release a map slot.", integer),
            Function(12, boolean, "Insert or replace a text-keyed text value.", integer, text, text),
            Function(13, boolean, "Insert or replace a text-keyed integer value.", integer, text, integer),
            Function(14, boolean, "Insert or replace an integer-keyed text value.", integer, integer, text),
            Function(15, boolean, "Insert or replace an integer-keyed integer value.", integer, integer, integer),
            Function(16, text, "Read a text value by text key; returns an empty string when absent. Use the text-key existence function to distinguish absence from an empty value.", integer, text),
            Function(17, integer, "Read an integer value by text key; use the text-key existence function to distinguish absence from zero.", integer, text),
            Function(18, text, "Read a text value by integer key; returns an empty string when absent. Use the integer-key existence function to distinguish absence from an empty value.", integer, integer),
            Function(19, integer, "Read an integer value by integer key; use the integer-key existence function to distinguish absence from zero.", integer, integer),
            Function(20, boolean, "Return whether a text key exists.", integer, text),
            Function(21, boolean, "Return whether an integer key exists.", integer, integer),
            Function(22, boolean, "Delete a text key and its value.", integer, text),
            Function(23, boolean, "Delete an integer key and its value.", integer, integer),
            Function(24, integer, "Create a fixed-length numeric array of 1 to 256 items, initially filled with zero.", integer),
            Function(25, integer, "Return the fixed length of a valid array.", integer),
            Function(26, number, "Read a value at a zero-based array position; returns zero for an invalid position.", integer, integer),
            Function(27, boolean, "Store a number at a zero-based array position.", integer, integer, number),
            Function(28, boolean, "Release an array slot.", integer)
        ];
        return new RuntimeLanguageBinding(languageId, [], members);
    }

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <stddef.h>
        #define RB_COLLECTION_LISTS 16
        #define RB_COLLECTION_LIST_LIMIT 256
        typedef struct { int active; int id; int count; int capacity; double values[RB_COLLECTION_LIST_LIMIT]; } rb_collection_list_state;
        static rb_collection_list_state rb_collection_lists[RB_COLLECTION_LISTS];
        static int rb_collection_next_list_id = 1000000;
        static int rb_collection_list_slot(int id) {
            if (id <= 0) return -1;
            for (int i = 0; i < RB_COLLECTION_LISTS; ++i) if (rb_collection_lists[i].active && rb_collection_lists[i].id == id) return i;
            return -1;
        }
        static int rb_collection_list_create(int capacity) {
            if (capacity < 1 || capacity > RB_COLLECTION_LIST_LIMIT) return 0;
            for (int i = 0; i < RB_COLLECTION_LISTS; ++i) if (!rb_collection_lists[i].active) {
                int id = rb_collection_next_list_id++;
                if (rb_collection_next_list_id < 1000000) rb_collection_next_list_id = 1000000;
                while (rb_collection_list_slot(id) >= 0) { id = rb_collection_next_list_id++; if (rb_collection_next_list_id < 1000000) rb_collection_next_list_id = 1000000; }
                rb_collection_lists[i].active = 1; rb_collection_lists[i].id = id; rb_collection_lists[i].count = 0; rb_collection_lists[i].capacity = capacity; return id;
            }
            return 0;
        }
        static int rb_collection_list_count(int id) { int i = rb_collection_list_slot(id); return i < 0 ? 0 : rb_collection_lists[i].count; }
        static int rb_collection_list_append(int id, double value) {
            int i = rb_collection_list_slot(id); if (i < 0 || rb_collection_lists[i].count >= rb_collection_lists[i].capacity) return 0;
            rb_collection_lists[i].values[rb_collection_lists[i].count++] = value; return 1;
        }
        static double rb_collection_list_get(int id, int position) {
            int i = rb_collection_list_slot(id); return i < 0 || position < 0 || position >= rb_collection_lists[i].count ? 0.0 : rb_collection_lists[i].values[position];
        }
        static int rb_collection_list_set(int id, int position, double value) {
            int i = rb_collection_list_slot(id); if (i < 0 || position < 0 || position >= rb_collection_lists[i].count) return 0;
            rb_collection_lists[i].values[position] = value; return 1;
        }
        static int rb_collection_list_remove(int id, int position) {
            int i = rb_collection_list_slot(id); if (i < 0 || position < 0 || position >= rb_collection_lists[i].count) return 0;
            for (int j = position + 1; j < rb_collection_lists[i].count; ++j) rb_collection_lists[i].values[j - 1] = rb_collection_lists[i].values[j];
            --rb_collection_lists[i].count; return 1;
        }
        static int rb_collection_list_clear(int id) { int i = rb_collection_list_slot(id); if (i < 0) return 0; rb_collection_lists[i].count = 0; return 1; }
        static int rb_collection_list_destroy(int id) { int i = rb_collection_list_slot(id); if (i < 0) return 0; rb_collection_lists[i].active = 0; rb_collection_lists[i].count = 0; return 1; }
        static int rb_collection_map_create(int type) { return rb_handle_create(type); }
        static int rb_collection_map_count(int id) { return rb_handle_count(id); }
        static int rb_collection_map_clear(int id) { return rb_handle_clear(id); }
        static int rb_collection_map_destroy(int id) { return rb_handle_destroy(id); }
        static int rb_collection_map_set_ss(int id, const char *key, const char *value) { return rb_handle_set_ss(id, key, value); }
        static int rb_collection_map_set_si(int id, const char *key, int value) { return rb_handle_set_si(id, key, value); }
        static int rb_collection_map_set_is(int id, int key, const char *value) { return rb_handle_set_is(id, key, value); }
        static int rb_collection_map_set_ii(int id, int key, int value) { return rb_handle_set_ii(id, key, value); }
        static const char *rb_collection_map_get_ss(int id, const char *key) { return rb_handle_get_ss(id, key); }
        static int rb_collection_map_get_si(int id, const char *key) { return rb_handle_get_si(id, key); }
        static const char *rb_collection_map_get_is(int id, int key) { return rb_handle_get_is(id, key); }
        static int rb_collection_map_get_ii(int id, int key) { return rb_handle_get_ii(id, key); }
        static int rb_collection_map_has_string(int id, const char *key) { return rb_handle_has_string(id, key); }
        static int rb_collection_map_has_integer(int id, int key) { return rb_handle_has_integer(id, key); }
        static int rb_collection_map_delete_string(int id, const char *key) { return rb_handle_delete_string(id, key); }
        static int rb_collection_map_delete_integer(int id, int key) { return rb_handle_delete_integer(id, key); }
        #define RB_COLLECTION_ARRAYS 16
        typedef struct { int active; int id; int length; double values[RB_COLLECTION_LIST_LIMIT]; } rb_collection_array_state;
        static rb_collection_array_state rb_collection_arrays[RB_COLLECTION_ARRAYS];
        static int rb_collection_next_array_id = 2000000;
        static int rb_collection_array_slot(int id) {
            for (int i = 0; i < RB_COLLECTION_ARRAYS; ++i) if (rb_collection_arrays[i].active && rb_collection_arrays[i].id == id) return i;
            return -1;
        }
        static int rb_collection_array_create(int length) {
            if (length < 1 || length > RB_COLLECTION_LIST_LIMIT) return 0;
            for (int i = 0; i < RB_COLLECTION_ARRAYS; ++i) if (!rb_collection_arrays[i].active) {
                int id = rb_collection_next_array_id++;
                if (rb_collection_next_array_id < 2000000) rb_collection_next_array_id = 2000000;
                while (rb_collection_array_slot(id) >= 0) { id = rb_collection_next_array_id++; if (rb_collection_next_array_id < 2000000) rb_collection_next_array_id = 2000000; }
                rb_collection_arrays[i].active = 1; rb_collection_arrays[i].id = id; rb_collection_arrays[i].length = length;
                for (int j = 0; j < length; ++j) rb_collection_arrays[i].values[j] = 0.0;
                return id;
            }
            return 0;
        }
        static int rb_collection_array_length(int id) { int i = rb_collection_array_slot(id); return i < 0 ? 0 : rb_collection_arrays[i].length; }
        static double rb_collection_array_get(int id, int position) {
            int i = rb_collection_array_slot(id); return i < 0 || position < 0 || position >= rb_collection_arrays[i].length ? 0.0 : rb_collection_arrays[i].values[position];
        }
        static int rb_collection_array_set(int id, int position, double value) {
            int i = rb_collection_array_slot(id); if (i < 0 || position < 0 || position >= rb_collection_arrays[i].length) return 0;
            rb_collection_arrays[i].values[position] = value; return 1;
        }
        static int rb_collection_array_destroy(int id) { int i = rb_collection_array_slot(id); if (i < 0) return 0; rb_collection_arrays[i].active = 0; rb_collection_arrays[i].length = 0; return 1; }
        """;
}
