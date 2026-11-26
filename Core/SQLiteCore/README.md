# SQLiteCore

SQLiteCore emits a C runtime that embeds the official SQLite amalgamation (`sqlite3.c`) and provides database open, SQL execution, tab-separated query output, and close helpers. Its stable runtime ID is `sqlite`; it automatically depends on ConsoleCore for query display.

Select **SQLite** in project Setup and provide the path to the official amalgamation source. KatjeCompiler copies that source beside generated C so it is compiled into the executable. See [Manual.md](Manual.md) for API details and limitations.
