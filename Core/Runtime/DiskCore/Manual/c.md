# DiskCore for C

`rb_disk_root_count()` and `rb_disk_root_at(index)` enumerate zero-based roots. `rb_disk_find_first(folder, mask, requiredAttributes)` returns a search handle or zero. While active, inspect `rb_disk_find_name`, `rb_disk_find_attributes`, and `rb_disk_find_size`; call `rb_disk_find_next(handle)` and always release with `rb_disk_find_close(handle)`. Attribute flags are directory=1, hidden=2, read-only=4, and regular file=8. Searches are non-recursive.
