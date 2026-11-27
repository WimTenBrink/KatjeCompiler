# HandleCore for JavaScript procedural C11

HandleCore supplies positive integer handles to bounded typed key/value records. Create handles with `HANDLE_CREATE(type)` and use the matching `HANDLE_SET_SS`, `HANDLE_SET_SI`, `HANDLE_SET_IS`, or `HANDLE_SET_II` operation. Type codes are `HANDLE_STRING_STRING` (1), `HANDLE_STRING_INTEGER` (2), `HANDLE_INTEGER_STRING` (3), and `HANDLE_INTEGER_INTEGER` (4). All four combinations are available.

Read with `HANDLE_GET_SS`, `HANDLE_GET_SI`, `HANDLE_GET_IS`, or `HANDLE_GET_II`. Use `HANDLE_HAS_STRING`/`HANDLE_HAS_INTEGER` to distinguish a missing key from an empty string or zero. Remove entries with `HANDLE_DELETE_STRING`/`HANDLE_DELETE_INTEGER`; manage the handle with `HANDLE_COUNT`, `HANDLE_CLEAR`, and `HANDLE_DESTROY`.

The runtime supports 32 active handles, 256 records per handle, and strings shorter than 256 UTF-8 bytes. Set/delete return 1 on success. A set of an existing key replaces its value.
