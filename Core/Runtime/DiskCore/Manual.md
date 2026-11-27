# DiskCore

DiskCore lists available roots and searches a specified folder using wildcard masks. Windows exposes mounted drive letters; Linux exposes `/`. Searches return handles and iterate one folder level at a time; they are not recursive.

Call `DiskFindFirst(folder, mask, requiredAttributes)`. A zero handle means no match or an inaccessible folder. Otherwise inspect `DiskFindName`, `DiskFindAttributes`, and `DiskFindSize`, call `DiskFindNext` for later matches, and call `DiskFindClose` even after iteration ends. Up to 16 simultaneous searches are supported.

Attribute bits: `DISK_ATTRIBUTE_DIRECTORY`=1, `DISK_ATTRIBUTE_HIDDEN`=2, `DISK_ATTRIBUTE_READ_ONLY`=4, and `DISK_ATTRIBUTE_FILE`=8. A required mask of zero accepts any matching entry; a nonzero mask requires all requested bits. Paths and wildcard matching follow platform conventions.
