# SQLiteCore for Pascal

Configure the official `sqlite3.c` amalgamation in Build Options. `SqliteOpen(path)` opens/creates the database and returns nonzero on success; `SqliteExec(sql)` executes SQL and returns an SQLite result code. `SqliteQuery(sql)` prints tab-separated query results. Always close with `SqliteClose()`.

Use prepared statements for application data: `SqlitePrepare(sql)` returns a statement handle; bind each `?` parameter with `SqliteBindInt`, `SqliteBindDouble`, or `SqliteBindText`; call `SqliteStep` until `SQLITE_DONE` (or process `SQLITE_ROW` results); access columns with `SqliteColumnInt`, `SqliteColumnDouble`, or `SqliteColumnText(statement, zeroBasedColumn, buffer, capacity)`; and release with `SqliteFinalize`. `SqliteLastError` and `SqliteLastInsertRowId` expose current status/ID.

Mark a Pascal record immediately before its type declaration with `{$DATABASE TABLE=table_name PRIMARYKEY=field_name}`. One optional simple relation can be declared with `FOREIGNKEY=field_name REFERENCES=parent_table(parent_field)`. The compiler creates the table when `SqliteOpen` succeeds. Field names and scalar types define columns (`String`/`Char` -> TEXT, real types -> REAL, other scalars -> INTEGER). Relations require `SqliteOpen` to enable SQLite foreign-key enforcement. Create referenced parent tables before dependent tables.
