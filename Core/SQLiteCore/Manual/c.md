# SQLiteCore runtime for C

This reference documents the SQLiteCore runtime as exposed to the C language core ('c'). Its language-specific names, signatures, generated C mappings, and example are listed below. Runtime helpers are included only when referenced by the program.

SQLiteCore embeds the official amalgamation and supports open/close, raw SQL execution, tab-separated query output, prepared statements, bound integer/real/text parameters, typed result-column access, error status, and last-insert IDs. Use `rb_sqlite_prepare`, bind each parameter, call `rb_sqlite_step`, read columns, and `rb_sqlite_finalize`. Use `rb_sqlite_exec` for DDL/trusted SQL; do not concatenate untrusted data into SQL. See the [SQLiteCore manual](../Manual.md) for database-record directives, relations, and setup.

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
