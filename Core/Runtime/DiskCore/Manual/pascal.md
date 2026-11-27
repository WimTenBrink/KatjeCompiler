# DiskCore for Pascal

`DiskRootCount()` and `DiskRoot(index)` enumerate zero-based roots. `DiskFindFirst(folder, mask, requiredAttributes)` returns a search handle or zero. While active, inspect `DiskFindName`, `DiskFindAttributes`, and `DiskFindSize`; call `DiskFindNext(handle)` and always release with `DiskFindClose(handle)`. Attribute flags are directory=1, hidden=2, read-only=4, and regular file=8. Searches are non-recursive.
