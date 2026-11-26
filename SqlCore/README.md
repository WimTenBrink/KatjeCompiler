# SqlCore

SqlCore is a standalone .NET 10 `ILanguageCore` that transpiles a documented, bounded CSV/TSV query and control-flow language to C11. It recognizes `.sql`, provides completion and syntax-highlighting metadata, and reports syntax errors with source line/column diagnostics. See `Manual.md` and the runnable stdin pipeline in `Samples/sales.sql`, its fixture `Samples/sales.csv`, and generated C `Samples/sales.generated.c`.
