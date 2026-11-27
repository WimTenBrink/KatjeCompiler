# SQLiteCore

SQLiteCore emits a C runtime that embeds the official SQLite amalgamation (`sqlite3.c`) and provides database open, SQL execution, tab-separated query output, and close helpers. Its stable runtime ID is `sqlite`; it automatically depends on ConsoleCore for query display.

When C source references SQLiteCore APIs, provide the official amalgamation source path in Build Options. KatjeCompiler copies that source beside generated C so it is compiled into the executable. See [Manual.md](Manual.md) for API details and limitations.
