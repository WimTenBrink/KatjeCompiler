# DiskCore for BASIC

`DISKROOTCOUNT()` and `DISKROOT$(index)` enumerate roots with zero-based indices. `DISKFINDFIRST(folder$, mask$, requiredAttributes)` returns a search handle or zero. While the handle is active, read `DISKFINDNAME$`, `DISKFINDATTRIBUTES`, and `DISKFINDSIZE`; advance with `DISKFINDNEXT(handle)` and release it with `DISKFINDCLOSE(handle)`. Required attribute constants are `DISK_ATTRIBUTE_DIRECTORY`, `DISK_ATTRIBUTE_HIDDEN`, `DISK_ATTRIBUTE_READ_ONLY`, and `DISK_ATTRIBUTE_FILE`; zero accepts any attributes. Searches are non-recursive.
