# HandleCore for Pascal

Create a typed integer handle with `HandleCreate(HANDLE_STRING_STRING)`, `HandleCreate(HANDLE_STRING_INTEGER)`, `HandleCreate(HANDLE_INTEGER_STRING)`, or `HandleCreate(HANDLE_INTEGER_INTEGER)`. All four combinations are available in this Pascal dialect.

Use `HandleSetStringString`, `HandleSetStringInteger`, `HandleSetIntegerString`, or `HandleSetIntegerInteger` to insert or replace records. Read with the corresponding `HandleGetStringString`, `HandleGetStringInteger`, `HandleGetIntegerString`, or `HandleGetIntegerInteger` function. `HandleHasStringKey` and `HandleHasIntegerKey` distinguish missing values from empty strings or numeric zero. `HandleDeleteStringKey` and `HandleDeleteIntegerKey` delete records; `HandleCount`, `HandleClear`, and `HandleDestroy` manage the container.

There can be at most 32 active handles and 256 records per handle. String keys and values must be shorter than 256 UTF-8 bytes. Insert/update and delete functions return 1 on success. Updating a key replaces its existing value. A string getter returns an empty string for a missing key; use the matching `HandleHas*Key` call to distinguish that case.
