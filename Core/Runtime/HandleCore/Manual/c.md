# HandleCore for C

Include the generated runtime with your program and create a handle using `rb_handle_create(RB_HANDLE_STRING_STRING)`, `RB_HANDLE_STRING_INTEGER`, `RB_HANDLE_INTEGER_STRING`, or `RB_HANDLE_INTEGER_INTEGER`. Handles are positive integers.

Use `rb_handle_set_ss`, `rb_handle_set_si`, `rb_handle_set_is`, or `rb_handle_set_ii` to insert or replace a record. Retrieve values with the corresponding `rb_handle_get_*` call. String getters return a borrowed pointer to the stored value (an empty string when missing); use `rb_handle_has_string` or `rb_handle_has_integer` to distinguish a missing key from a stored empty string or zero. `rb_handle_delete_string` and `rb_handle_delete_integer` remove records. `rb_handle_count`, `rb_handle_clear`, and `rb_handle_destroy` inspect and manage a handle.

The runtime allows 32 active handles, up to 256 records each, with string keys and values shorter than 256 UTF-8 bytes. A successful insert/update or delete returns 1. Updating a key replaces its value. Borrowed string pointers remain valid only until the next mutation, clear, or destroy of that handle.
