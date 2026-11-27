# HandleCore for Lisp integer subset

This language binding exposes the integer/integer HandleCore operations. Create a handle with `HANDLE_CREATE(HANDLE_INTEGER_INTEGER)`, then use `HANDLE_SET_II(handle,key,value)`, `HANDLE_GET_II(handle,key)`, and `HANDLE_HAS_INTEGER(handle,key)`. Use `HANDLE_DELETE_INTEGER`, `HANDLE_COUNT`, `HANDLE_CLEAR`, and `HANDLE_DESTROY` for record and handle lifecycle operations.

There are 32 active handle slots and 256 records per handle. Set/delete return 1 on success; a set replaces an existing value for the same key. Other handle type codes are not exposed because this language binding does not support string values.
