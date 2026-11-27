# HandleCore for PL/M bounded

This bounded PL/M subset supports integer/integer records. Create a handle with `HANDLE_CREATE(HANDLE_INTEGER_INTEGER)`, then use `HANDLE_SET_II(handle, key, value)` to insert or replace a record and `HANDLE_GET_II(handle, key)` to read it. `HANDLE_HAS_INTEGER(handle, key)` distinguishes a missing key from a stored zero. Remove entries with `HANDLE_DELETE_INTEGER`; manage the handle with `HANDLE_COUNT`, `HANDLE_CLEAR`, and `HANDLE_DESTROY`.

The runtime supports 32 active handles and 256 records per handle. Set/delete return 1 on success; invalid handles or a full record set return 0. Setting an existing key replaces its value.
