# Bounded collections for BASIC

Arrays, lists, and maps use fixed-size storage so their memory needs stay predictable. `ARRAYCREATE(length)` creates a numeric array of 1 to 256 zero-filled values. Positions start at zero; use `ARRAYGET` and `ARRAYSET` to read or update an item, `ARRAYLENGTH` for its fixed size, and `ARRAYDESTROY` to release it.

`LISTCREATE(capacity)` creates a numeric list for 1 to 256 values; positions start at zero. Append with `LISTAPPEND`, read or replace with `LISTGET`/`LISTSET`, remove with `LISTREMOVE`, and check `LISTCOUNT`. A full list rejects an append. Clear with `LISTCLEAR` or release its slot with `LISTDESTROY`.

`MAPCREATE(type)` creates a bounded map with one of four key/value types: 1 text/text, 2 text/integer, 3 integer/text, or 4 integer/integer. Use the matching `MAPSET...`, `MAPGET...`, `MAPHAS...`, and `MAPDELETE...` functions. Maps have the HandleCore capacity limit of 256 pairs; text keys and values are limited to 255 bytes. Check whether a key exists separately when zero or an empty string could be a stored value. Clear and destroy maps with `MAPCLEAR` and `MAPDESTROY`.
