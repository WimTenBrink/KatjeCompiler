# FileCore

FileCore emits portable C standard-I/O helpers for opening up to 32 numbered file channels, closing files, reading/writing text, and checking end-of-file. Its stable runtime ID is `file`; it has no other KatjeCompiler Core dependency.

Select **File I/O** on the project's Setup page to include it. File channels are process-local and paths are interpreted relative to the program's working directory unless an absolute path is supplied. See [Manual.md](Manual.md) for mode names and function behavior.
