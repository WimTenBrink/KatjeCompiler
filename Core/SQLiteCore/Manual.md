# SQLiteCore Manual

SQLiteCore embeds SQLite from the official C amalgamation. Set the `sqlite3.c` path in Build Options; KatjeCompiler copies it beside generated C and compiles it into the executable, so no SQLite shared library is needed at runtime. Obtain the amalgamation from [sqlite.org](https://www.sqlite.org/download.html) and retain its included license/blessing terms.

The runtime supports C, Pascal, and COBOL and depends on ConsoleCore for query display. The SQL language core remains an independent SQL pipeline; it is not the SQLite runtime. C calls the `rb_sqlite_*` APIs, Pascal uses `Sqlite*` functions, and COBOL uses `CALL "SQLITE-*" USING ... RETURNING ...`.

## API

| Operation | Behavior |
|---|---|
| Open/close | `rb_sqlite_open(path)` returns nonzero on success; `rb_sqlite_close()` finalizes active statements and closes the database. |
| Execute/query | `rb_sqlite_exec(sql)` executes SQL; `rb_sqlite_query(sql)` prints tab-separated query results. Both return SQLite result codes. |
| Prepare/bind | `rb_sqlite_prepare(sql)` returns a statement handle. Bind one-based parameters with `rb_sqlite_bind_int`, `rb_sqlite_bind_double`, or `rb_sqlite_bind_text`. |
| Step/read/finalize | `rb_sqlite_step` returns `SQLITE_ROW`, `SQLITE_DONE`, or an error. Read zero-based columns with `rb_sqlite_column_int`, `rb_sqlite_column_double`, and `rb_sqlite_column_text_copy`; release with `rb_sqlite_finalize`. |
| Status/IDs | `rb_sqlite_last_error()` returns the latest SQLite result code; `rb_sqlite_last_insert_rowid()` returns the last inserted row ID. |

Use prepared statements and bound values for application data. `SqliteExec` remains useful for DDL and trusted SQL, but does not bind parameters. Reset/reprepare a statement before reusing a handle; finalize each handle when done.

## Database records and relations

Mark a Pascal record directly before its type declaration with `{$DATABASE TABLE=employees PRIMARYKEY=id FOREIGNKEY=department_id REFERENCES=departments(id)}`. For COBOL, place `*> $DATABASE TABLE=employees PRIMARYKEY=EMPLOYEE-ID FOREIGNKEY=DEPARTMENT-ID REFERENCES=departments(id)` directly before a level-01 group. The compiler creates marked tables after `SqliteOpen`/`SQLITE-OPEN` succeeds. Field names and scalar types define the columns: Pascal String/Char and COBOL X/A PIC fields become TEXT, decimal/real fields become REAL, and integer fields become INTEGER. Each record supports one primary key and one optional foreign-key relationship. Declare referenced tables first. Foreign-key enforcement is enabled when opening the database. Nested records, repeated fields/arrays, composite keys, and multiple relations are not supported.

## Example

```c
if (!rb_sqlite_open("sample.db")) return 1;
if (rb_sqlite_exec("CREATE TABLE IF NOT EXISTS items(id INTEGER PRIMARY KEY, name TEXT);") != SQLITE_OK) return 2;
int statement = rb_sqlite_prepare("INSERT INTO items(name) VALUES (?)");
if (!statement) return rb_sqlite_last_error();
rb_sqlite_bind_text(statement, 1, "example");
int status = rb_sqlite_step(statement);
rb_sqlite_finalize(statement);
if (status != SQLITE_DONE) return status;
if (rb_sqlite_query("SELECT id, name FROM items;") != SQLITE_OK) return rb_sqlite_last_error();
return rb_sqlite_close() == SQLITE_OK ? 0 : 3;
```
