# HandleCore for BASIC

A handle is an integer returned by `HANDLE_CREATE(type)`. Type constants are `HANDLE_STRING_STRING`, `HANDLE_STRING_INTEGER`, `HANDLE_INTEGER_STRING`, and `HANDLE_INTEGER_INTEGER`. This BASIC runtime supports all four key/value combinations.

Use the matching `HANDLE_SET_SS`, `HANDLE_SET_SI`, `HANDLE_SET_IS`, or `HANDLE_SET_II` to insert or replace a value. `HANDLE_GET_SS$(handle,key)`, `HANDLE_GET_SI`, `HANDLE_GET_IS$(handle,key)`, and `HANDLE_GET_II` read a value. `HANDLE_HAS_STRING` or `HANDLE_HAS_INTEGER` distinguishes a missing key from an empty string or numeric zero. `HANDLE_DELETE_STRING` and `HANDLE_DELETE_INTEGER` remove one record. `HANDLE_COUNT`, `HANDLE_CLEAR`, and `HANDLE_DESTROY` inspect, empty, or release a handle.

Handles support at most 32 simultaneously active instances, each with 256 records. String keys and values are UTF-8 byte strings shorter than 256 bytes. Insert/update returns 1 on success; invalid handle/type, full capacity, or oversized strings return 0. Keys are unique within each handle; setting an existing key replaces its value. String lookups return an empty string when the key is absent, so check the corresponding `HANDLE_HAS_*` function when needed.
