# HandleCore for Modula-2 bounded

This binding supports integer-key/integer-value records. Create a handle with `HANDLE_CREATE(HANDLE_INTEGER_INTEGER)`, then use `HANDLE_SET_II(handle, key, value)` and `HANDLE_GET_II(handle, key)`. Use `HANDLE_HAS_INTEGER(handle, key)` to distinguish a missing key from a stored zero, and `HANDLE_DELETE_INTEGER(handle, key)` to remove an entry. `HANDLE_COUNT`, `HANDLE_CLEAR`, and `HANDLE_DESTROY` manage the handle lifecycle.

The runtime supports 32 active handles and 256 records per handle. Set/delete return 1 on success. Setting an existing key replaces its value.
