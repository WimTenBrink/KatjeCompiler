# Bounded collections for Pascal

Arrays, lists, and maps use fixed-size storage so their memory needs stay predictable. `ArrayCreate(length)` creates a numeric array of 1 to 256 zero-filled values. Positions start at zero; use `ArrayGet` and `ArraySet` to read or update an item, `ArrayLength` for its fixed size, and `ArrayDestroy` to release it.

`ListCreate(capacity)` creates a numeric list for 1 to 256 values; indexes start at zero. Append with `ListAppend`, read or replace with `ListGet`/`ListSet`, remove with `ListRemove`, and check `ListCount`. A full list rejects an append. Clear with `ListClear` or release its slot with `ListDestroy`.

`MapCreate(type)` creates a bounded map with one of four key/value types: 1 text/text, 2 text/integer, 3 integer/text, or 4 integer/integer. Use the matching `MapSet...`, `MapGet...`, `MapHas...`, and `MapDelete...` functions. Maps hold up to 256 pairs; text keys and values are limited to 255 bytes. Check key existence separately when zero or an empty string could be a stored value. Clear and destroy maps with `MapClear` and `MapDestroy`.
