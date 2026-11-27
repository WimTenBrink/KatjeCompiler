# DiskCore

DiskCore enumerates disk roots and provides up to 16 simultaneous handle-based searches for files and directories. `FindFirst(folder, mask, requiredAttributes)` returns a handle for the first matching entry or zero; use `FindNext` until it returns false, inspect the current name/attributes/size, and always call `FindClose`.

Attribute flags are directory=1, hidden=2, read-only=4, and regular file=8. A required-attributes value of zero accepts any entry; otherwise every requested bit must be present. Searches are non-recursive and use platform wildcard matching. The core supports BASIC, C, and Pascal on Windows and Linux.
