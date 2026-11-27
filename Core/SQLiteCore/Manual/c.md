# SQLiteCore runtime for C

This reference documents the SQLiteCore runtime as exposed to the C language core ('c'). Its language-specific names, signatures, generated C mappings, and example are listed below. Runtime helpers are included only when referenced by the program.

SQLiteCore provides SQLite through the official C amalgamation when its C APIs are referenced. Set the official `sqlite3.c` path in Build Options. The build copies it into the project's `src` directory and compiles it into the executable; no SQLite shared library is required at runtime. Obtain the amalgamation from [sqlite.org](https://www.sqlite.org/download.html) and comply with the SQLite blessing/license terms included with the source distribution.

SQLiteCore declares a dependency on ConsoleCore, which the build composer includes automatically. `rb_sqlite_query` writes column names and text-formatted row values to standard output, separated by tabs; it does not provide typed result callbacks or parameter binding. See [native-language examples](../../RuntimeCore/LanguageExamples.md#sqlitecore); SQLiteCore currently exposes its API to C source only, and the SQL pipeline language is independent of SQLite.

## API

| C API | Behavior |
|---|---|
| `rb_sqlite_open(const char *path)` | Closes any currently open database and opens the specified database path; returns nonzero on success. |
| `rb_sqlite_exec(const char *sql)` | Executes a SQL statement or statement sequence; returns an SQLite result code and writes any error message to standard error. |
| `rb_sqlite_query(const char *sql)` | Executes a query, writes tab-separated column names and values to standard output, and returns an SQLite result code. |
| `rb_sqlite_close(void)` | Closes the current database; returns an SQLite result code. |

Use SQL parameters safely: these wrappers accept SQL strings directly and do not escape or bind data for you. Avoid constructing SQL by concatenating untrusted input. Check return values and close the database when finished.

## Example

```c
if (!rb_sqlite_open("sample.db")) return 1;
if (rb_sqlite_exec("CREATE TABLE IF NOT EXISTS items(name TEXT);") != SQLITE_OK) return 2;
if (rb_sqlite_exec("INSERT INTO items(name) VALUES ('example');") != SQLITE_OK) return 3;
if (rb_sqlite_query("SELECT name FROM items;") != SQLITE_OK) return 4;
return rb_sqlite_close() == SQLITE_OK ? 0 : 5;
```
