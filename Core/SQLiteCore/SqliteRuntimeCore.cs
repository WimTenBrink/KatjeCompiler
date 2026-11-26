namespace RuntimeCore.SQLite;

public sealed class SqliteRuntimeCore : IRuntimeCore
{
    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase) { ["c"] = DefineCBindings };

    private static readonly string[] Functions = ["rb_sqlite_open", "rb_sqlite_exec", "rb_sqlite_query", "rb_sqlite_close"];

    public RuntimeCoreDefinition Definition { get; } = new(
        "sqlite", "SQLite", "Embeds the SQLite amalgamation and provides open, SQL execution, query output, and close helpers.", ["console"], Functions,
        RequiresSqliteAmalgamation: true, SupportedLanguageIds: ["c"]);

    public IReadOnlyDictionary<string, RuntimeLanguageBinding> DefineLanguageBindings() =>
        new Dictionary<string, RuntimeLanguageBinding>(StringComparer.OrdinalIgnoreCase) { ["c"] = DefineCBindings() };

    private static RuntimeLanguageBinding DefineCBindings() => new("c",
        [new("sqlite-database", "sqlite3 *"), new("sql", "const char *")],
        [
            new(RuntimeLanguageMemberKind.Function, "rb_sqlite_open", [new("path", "const char *")], "int", GeneratedCName: "rb_sqlite_open"),
            new(RuntimeLanguageMemberKind.Function, "rb_sqlite_exec", [new("sql", "const char *")], "int", GeneratedCName: "rb_sqlite_exec"),
            new(RuntimeLanguageMemberKind.Function, "rb_sqlite_query", [new("sql", "const char *")], "int", GeneratedCName: "rb_sqlite_query"),
            new(RuntimeLanguageMemberKind.Function, "rb_sqlite_close", [], "int", GeneratedCName: "rb_sqlite_close")
        ]);

    public string GetSourceTemplate(RuntimeCoreContext context)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(context.SqliteAmalgamationPath);
        string path = Path.GetFullPath(context.SqliteAmalgamationPath);
        if (!File.Exists(path) || !Path.GetFileName(path).Equals("sqlite3.c", StringComparison.OrdinalIgnoreCase))
            throw new FileNotFoundException("Choose the official SQLite amalgamation source file named sqlite3.c on the Setup page.", path);
        return """
            #include "sqlite3.h"
            #include <stdio.h>
            static sqlite3 *rb_sqlite_db;
            static int rb_sqlite_open(const char *path) {
                if (rb_sqlite_db) { sqlite3_close(rb_sqlite_db); rb_sqlite_db = NULL; }
                return path && sqlite3_open(path, &rb_sqlite_db) == SQLITE_OK;
            }
            static int rb_sqlite_exec(const char *sql) {
                if (!rb_sqlite_db || !sql) return SQLITE_MISUSE;
                char *error = NULL; int result = sqlite3_exec(rb_sqlite_db, sql, NULL, NULL, &error);
                if (error) { fputs(error, stderr); fputc(10, stderr); sqlite3_free(error); }
                return result;
            }
            static int rb_sqlite_query(const char *sql) {
                if (!rb_sqlite_db || !sql) return SQLITE_MISUSE;
                sqlite3_stmt *statement = NULL;
                int result = sqlite3_prepare_v2(rb_sqlite_db, sql, -1, &statement, NULL);
                if (result != SQLITE_OK) return result;
                int columns = sqlite3_column_count(statement);
                for (int column = 0; column < columns; ++column) {
                    if (column) fputc(9, stdout);
                    rb_console_write_text(sqlite3_column_name(statement, column));
                }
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
                return result == SQLITE_DONE ? SQLITE_OK : result;
            }
            static int rb_sqlite_close(void) {
                if (!rb_sqlite_db) return SQLITE_OK;
                int result = sqlite3_close(rb_sqlite_db); if (result == SQLITE_OK) rb_sqlite_db = NULL; return result;
            }
            """;
    }
}
