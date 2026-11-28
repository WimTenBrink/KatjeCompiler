# Bounded collections for C

Arrays, lists, and maps use fixed-size storage. `rb_collection_array_create(length)` creates a numeric array with 1 to 256 zero-filled values; indexes are zero-based. Read or update values with `rb_collection_array_get` and `rb_collection_array_set`, check the fixed size with `rb_collection_array_length`, and release it with `rb_collection_array_destroy`.

`rb_collection_list_create(capacity)` creates a numeric list with room for 1 to 256 values; indexes are zero-based. Append with `rb_collection_list_append`, inspect or update values with `rb_collection_list_get` and `rb_collection_list_set`, remove an item with `rb_collection_list_remove`, and query its size with `rb_collection_list_count`. Full lists reject appends. Clear or release a list with `rb_collection_list_clear` and `rb_collection_list_destroy`.

`rb_collection_map_create(type)` creates a typed map: 1 text/text, 2 text/integer, 3 integer/text, or 4 integer/integer. The matching set/get helpers access each pairing; `rb_collection_map_has_string` and `rb_collection_map_has_integer` distinguish absent keys from empty or zero values. Maps hold up to 256 pairs and each text key or value is limited to 255 bytes. Clear or release a map with `rb_collection_map_clear` and `rb_collection_map_destroy`.
