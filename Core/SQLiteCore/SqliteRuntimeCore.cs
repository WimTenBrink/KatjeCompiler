namespace RuntimeCore.SQLite;

public sealed class SqliteRuntimeCore : IRuntimeCore
{
    private static readonly string[] Functions = [
        "rb_sqlite_open", "rb_sqlite_exec", "rb_sqlite_query", "rb_sqlite_close", "rb_sqlite_prepare",
        "rb_sqlite_bind_int", "rb_sqlite_bind_double", "rb_sqlite_bind_text", "rb_sqlite_step",
        "rb_sqlite_column_int", "rb_sqlite_column_double", "rb_sqlite_column_text_copy", "rb_sqlite_finalize",
        "rb_sqlite_last_error", "rb_sqlite_last_insert_rowid"
    ];

    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["c"] = DefineCBindings,
            ["pascal"] = DefinePascalBindings,
            ["cobol"] = DefineCobolBindings
        };

    public RuntimeCoreDefinition Definition { get; } = new(
        "sqlite", "SQLite", "Embedded SQLite with raw SQL, prepared statements, bound parameters, and typed column access.", ["console"], Functions,
        RequiresSqliteAmalgamation: true, SupportedLanguageIds: ["c", "pascal", "cobol"]);

    public IReadOnlyDictionary<string, RuntimeLanguageBinding> DefineLanguageBindings() =>
        LanguageBindings.ToDictionary(binding => binding.Key, binding => binding.Value(), StringComparer.OrdinalIgnoreCase);

    private static RuntimeLanguageBinding DefineCBindings() => CreateBinding("c", Functions);

    private static RuntimeLanguageBinding DefinePascalBindings() => CreateBinding("pascal", [
        "SqliteOpen", "SqliteExec", "SqliteQuery", "SqliteClose", "SqlitePrepare", "SqliteBindInt", "SqliteBindDouble",
        "SqliteBindText", "SqliteStep", "SqliteColumnInt", "SqliteColumnDouble", "SqliteColumnText", "SqliteFinalize",
        "SqliteLastError", "SqliteLastInsertRowId"]);

    private static RuntimeLanguageBinding DefineCobolBindings() => CreateBinding("cobol", [
        "SQLITE-OPEN", "SQLITE-EXEC", "SQLITE-QUERY", "SQLITE-CLOSE", "SQLITE-PREPARE", "SQLITE-BIND-INT",
        "SQLITE-BIND-DOUBLE", "SQLITE-BIND-TEXT", "SQLITE-STEP", "SQLITE-COLUMN-INT", "SQLITE-COLUMN-DOUBLE",
        "SQLITE-COLUMN-TEXT", "SQLITE-FINALIZE", "SQLITE-LAST-ERROR", "SQLITE-LAST-INSERT-ROWID"]);

    private static RuntimeLanguageBinding CreateBinding(string languageId, IReadOnlyList<string> names)
    {
        string integer = languageId == "c" ? "int" : "INTEGER";
        string integer64 = languageId == "c" ? "int64_t" : "INTEGER64";
        string number = languageId == "c" ? "double" : "REAL";
        string text = languageId == "c" ? "const char *" : "STRING";
        var members = new List<RuntimeLanguageMember>
        {
            new(RuntimeLanguageMemberKind.Function, names[0], [new("path", text)], integer, "Open or create the database file; returns nonzero on success.", Functions[0]),
            new(RuntimeLanguageMemberKind.Function, names[1], [new("sql", text)], integer, "Execute one or more SQL statements and return an SQLite result code.", Functions[1]),
            new(RuntimeLanguageMemberKind.Function, names[2], [new("sql", text)], integer, "Execute a query and print tab-separated rows through ConsoleCore.", Functions[2]),
            new(RuntimeLanguageMemberKind.Function, names[3], [], integer, "Close the database and finalize active statements.", Functions[3]),
            new(RuntimeLanguageMemberKind.Function, names[4], [new("sql", text)], integer, "Prepare one SQL statement and return a statement handle, or zero.", Functions[4]),
            new(RuntimeLanguageMemberKind.Function, names[5], [new("statement", integer), new("index", integer), new("value", integer64)], integer, "Bind a signed integer to a one-based prepared-statement parameter index.", Functions[5]),
            new(RuntimeLanguageMemberKind.Function, names[6], [new("statement", integer), new("index", integer), new("value", number)], integer, "Bind a floating-point number to a one-based parameter index.", Functions[6]),
            new(RuntimeLanguageMemberKind.Function, names[7], [new("statement", integer), new("index", integer), new("value", text)], integer, "Bind text safely to a one-based parameter index.", Functions[7]),
            new(RuntimeLanguageMemberKind.Function, names[8], [new("statement", integer)], integer, "Step a prepared statement; compare with SQLITE_ROW or SQLITE_DONE.", Functions[8]),
            new(RuntimeLanguageMemberKind.Function, names[9], [new("statement", integer), new("column", integer)], integer64, "Read an integer result column by zero-based index.", Functions[9]),
            new(RuntimeLanguageMemberKind.Function, names[10], [new("statement", integer), new("column", integer)], number, "Read a real result column by zero-based index.", Functions[10]),
            new(RuntimeLanguageMemberKind.Function, names[11], [new("statement", integer), new("column", integer), new("buffer", text), new("capacity", integer)], integer, "Copy a text result column to a caller buffer; returns nonzero on success.", Functions[11]),
            new(RuntimeLanguageMemberKind.Function, names[12], [new("statement", integer)], integer, "Finalize a prepared statement and release its handle.", Functions[12]),
            new(RuntimeLanguageMemberKind.Function, names[13], [], integer, "Return the most recent SQLite result code.", Functions[13]),
            new(RuntimeLanguageMemberKind.Function, names[14], [], integer64, "Return the last inserted row ID.", Functions[14]),
            new(RuntimeLanguageMemberKind.Constant, "SQLITE_OK", [], integer, "Operation succeeded (0)."),
            new(RuntimeLanguageMemberKind.Constant, "SQLITE_ROW", [], integer, "Prepared statement produced a row (100)."),
            new(RuntimeLanguageMemberKind.Constant, "SQLITE_DONE", [], integer, "Prepared statement completed (101).")
        };
        return new RuntimeLanguageBinding(languageId, [new("sqlite-statement", "sqlite3_stmt *", "Opaque prepared-statement handle.")], members);
    }

    public string GetSourceTemplate(RuntimeCoreContext context)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(context.SqliteAmalgamationPath);
        string path = Path.GetFullPath(context.SqliteAmalgamationPath);
        if (!File.Exists(path) || !Path.GetFileName(path).Equals("sqlite3.c", StringComparison.OrdinalIgnoreCase))
            throw new FileNotFoundException("Choose the official SQLite amalgamation source file named sqlite3.c on the Setup page.", path);
        return """
            #include "sqlite3.h"
            #include <stdio.h>
            #include <stdint.h>
            #include <string.h>
            #define RB_SQLITE_MAX_STATEMENTS 64
            static sqlite3 *rb_sqlite_db;
            static sqlite3_stmt *rb_sqlite_statements[RB_SQLITE_MAX_STATEMENTS];
            static int rb_sqlite_last_result = SQLITE_OK;
            static int rb_sqlite_close(void);
            static int rb_sqlite_statement_slot(int handle) { return handle >= 1 && handle <= RB_SQLITE_MAX_STATEMENTS && rb_sqlite_statements[handle - 1] ? handle - 1 : -1; }
            static int rb_sqlite_open(const char *path) {
                if (!path || !path[0]) { rb_sqlite_last_result = SQLITE_MISUSE; return 0; }
                if (rb_sqlite_db) { int close_result = rb_sqlite_close(); if (close_result != SQLITE_OK) return 0; }
                int result = sqlite3_open(path, &rb_sqlite_db);
                if (result != SQLITE_OK) {
                    if (rb_sqlite_db) { sqlite3_close(rb_sqlite_db); rb_sqlite_db = NULL; }
                    rb_sqlite_last_result = result; return 0;
                }
                result = sqlite3_exec(rb_sqlite_db, "PRAGMA foreign_keys=ON;", NULL, NULL, NULL);
                if (result != SQLITE_OK) { sqlite3_close(rb_sqlite_db); rb_sqlite_db = NULL; rb_sqlite_last_result = result; return 0; }
                rb_sqlite_last_result = SQLITE_OK; return 1;
            }
            static int rb_sqlite_exec(const char *sql) {
                if (!rb_sqlite_db || !sql) return rb_sqlite_last_result = SQLITE_MISUSE;
                char *error = NULL; int result = sqlite3_exec(rb_sqlite_db, sql, NULL, NULL, &error);
                if (error) { fputs(error, stderr); fputc(10, stderr); sqlite3_free(error); }
                return rb_sqlite_last_result = result;
            }
            static int rb_sqlite_query(const char *sql) {
                if (!rb_sqlite_db || !sql) return rb_sqlite_last_result = SQLITE_MISUSE;
                sqlite3_stmt *statement = NULL;
                int result = sqlite3_prepare_v2(rb_sqlite_db, sql, -1, &statement, NULL);
                if (result != SQLITE_OK) return rb_sqlite_last_result = result;
                int columns = sqlite3_column_count(statement);
                for (int column = 0; column < columns; ++column) { if (column) fputc(9, stdout); rb_console_write_text(sqlite3_column_name(statement, column)); }
                if (columns) rb_console_newline();
                while ((result = sqlite3_step(statement)) == SQLITE_ROW) {
                    for (int column = 0; column < columns; ++column) {
                        if (column) fputc(9, stdout);
                        const unsigned char *value = sqlite3_column_text(statement, column);
                        rb_console_write_text(value ? (const char *)value : "NULL");
                    }
                    rb_console_newline();
                }
                sqlite3_finalize(statement);
                return rb_sqlite_last_result = result == SQLITE_DONE ? SQLITE_OK : result;
            }
            static int rb_sqlite_prepare(const char *sql) {
                if (!rb_sqlite_db || !sql) { rb_sqlite_last_result = SQLITE_MISUSE; return 0; }
                int slot = -1; for (int i = 0; i < RB_SQLITE_MAX_STATEMENTS; ++i) if (!rb_sqlite_statements[i]) { slot = i; break; }
                if (slot < 0) { rb_sqlite_last_result = SQLITE_BUSY; return 0; }
                int result = sqlite3_prepare_v2(rb_sqlite_db, sql, -1, &rb_sqlite_statements[slot], NULL);
                if (result != SQLITE_OK) { rb_sqlite_last_result = result; return 0; }
                rb_sqlite_last_result = SQLITE_OK; return slot + 1;
            }
            static int rb_sqlite_bind_int(int handle, int index, int64_t value) {
                int slot = rb_sqlite_statement_slot(handle); if (slot < 0 || index < 1) return rb_sqlite_last_result = SQLITE_MISUSE;
                return rb_sqlite_last_result = sqlite3_bind_int64(rb_sqlite_statements[slot], index, value);
            }
            static int rb_sqlite_bind_double(int handle, int index, double value) {
                int slot = rb_sqlite_statement_slot(handle); if (slot < 0 || index < 1) return rb_sqlite_last_result = SQLITE_MISUSE;
                return rb_sqlite_last_result = sqlite3_bind_double(rb_sqlite_statements[slot], index, value);
            }
            static int rb_sqlite_bind_text(int handle, int index, const char *value) {
                int slot = rb_sqlite_statement_slot(handle); if (slot < 0 || index < 1) return rb_sqlite_last_result = SQLITE_MISUSE;
                return rb_sqlite_last_result = sqlite3_bind_text(rb_sqlite_statements[slot], index, value ? value : "", -1, SQLITE_TRANSIENT);
            }
            static int rb_sqlite_step(int handle) {
                int slot = rb_sqlite_statement_slot(handle); if (slot < 0) return rb_sqlite_last_result = SQLITE_MISUSE;
                return rb_sqlite_last_result = sqlite3_step(rb_sqlite_statements[slot]);
            }
            static int64_t rb_sqlite_column_int(int handle, int column) {
                int slot = rb_sqlite_statement_slot(handle); if (slot < 0 || column < 0) { rb_sqlite_last_result = SQLITE_MISUSE; return 0; }
                rb_sqlite_last_result = SQLITE_OK; return sqlite3_column_int64(rb_sqlite_statements[slot], column);
            }
            static double rb_sqlite_column_double(int handle, int column) {
                int slot = rb_sqlite_statement_slot(handle); if (slot < 0 || column < 0) { rb_sqlite_last_result = SQLITE_MISUSE; return 0.0; }
                rb_sqlite_last_result = SQLITE_OK; return sqlite3_column_double(rb_sqlite_statements[slot], column);
            }
            static int rb_sqlite_column_text_copy(int handle, int column, char *buffer, int capacity) {
                int slot = rb_sqlite_statement_slot(handle); if (slot < 0 || column < 0 || !buffer || capacity < 1) return rb_sqlite_last_result = SQLITE_MISUSE;
                const unsigned char *value = sqlite3_column_text(rb_sqlite_statements[slot], column);
                int length = sqlite3_column_bytes(rb_sqlite_statements[slot], column); if (!value) length = 0;
                if (length >= capacity) length = capacity - 1;
                if (length) memcpy(buffer, value, (size_t)length); buffer[length] = '\0';
                rb_sqlite_last_result = SQLITE_OK; return 1;
            }
            static int rb_sqlite_finalize(int handle) {
                int slot = rb_sqlite_statement_slot(handle); if (slot < 0) return rb_sqlite_last_result = SQLITE_MISUSE;
                int result = sqlite3_finalize(rb_sqlite_statements[slot]); rb_sqlite_statements[slot] = NULL;
                return rb_sqlite_last_result = result;
            }
            static int rb_sqlite_last_error(void) { return rb_sqlite_last_result; }
            static int64_t rb_sqlite_last_insert_rowid(void) { return rb_sqlite_db ? sqlite3_last_insert_rowid(rb_sqlite_db) : 0; }
            static int rb_sqlite_close(void) {
                if (!rb_sqlite_db) return rb_sqlite_last_result = SQLITE_OK;
                for (int i = 0; i < RB_SQLITE_MAX_STATEMENTS; ++i) if (rb_sqlite_statements[i]) { sqlite3_finalize(rb_sqlite_statements[i]); rb_sqlite_statements[i] = NULL; }
                int result = sqlite3_close(rb_sqlite_db); if (result == SQLITE_OK) rb_sqlite_db = NULL;
                return rb_sqlite_last_result = result;
            }
            """;
    }
}
