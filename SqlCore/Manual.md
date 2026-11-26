# SQL C11 pipeline manual

SqlCore is an independent `ILanguageCore` for `.sql` files. It translates a deliberately bounded, single-stream SQL-like language to portable C11. The generated program reads the declared CSV/TSV file from its current working directory and writes query output to stdout.

## Input schemas

```sql
STREAM sales FROM STDIN FORMAT CSV HEADER (region TEXT, product TEXT, quantity INTEGER, revenue REAL);
```

Exactly one stream is supported per source file. `STREAM name FROM STDIN FORMAT CSV|TSV [HEADER] (column type, ...);` reads piped input from standard input; `HEADER` skips the first record. The earlier file form (`STREAM name (schema) FROM "path" FORMAT CSV|TSV [HEADER];`) remains supported. Each data record must have the declared number of fields. CSV input supports quoted fields and doubled quotes but not quoted delimiters or embedded newlines; TSV input is delimiter-separated. Input records longer than the generated 8191-byte line payload are not a supported case.

## Statements and expressions

- `DECLARE name INTEGER|REAL|TEXT;` and `SET name = expression;` (`@name` is also accepted when referencing a variable).
- `IF expression THEN ... [ELSE ...] END IF;` and `WHILE expression DO ... END WHILE;`.
- `PRINT 'text';`, `PRINT text_variable;`, or `PRINT numeric_expression;`.
- `SELECT field-or-arithmetic-expression [AS alias], ... FROM stream [WHERE expression] [GROUP BY field, ...] [HAVING expression] [ORDER BY selected_name [ASC|DESC]] [LIMIT nonnegative_integer] [TO STDOUT FORMAT CSV|TSV|TABLE [HEADER]];` The earlier `TO CSV|TSV|TABLE` form is also accepted and retains its header row.
- `COUNT(*)`, `COUNT(field)`, `SUM(field)`, `AVG(field)`, `MIN(field)`, and `MAX(field)`. Aggregate arguments are one numeric field, except COUNT which also accepts `*` or a field. Grouping supports up to four text/numeric input fields and at most eight output projections; grouped projections must be group keys or aggregates. HAVING can refer to an aggregate's selected alias.
- Arithmetic `+ - * / %`, comparisons `= == != <> < <= > >=`, and `AND OR NOT` are supported. Numeric field conversions use `strtod`.
- Output defaults to `TABLE` (tab-separated display); CSV values are quoted and escaped. TSV output is tab-delimited. `ORDER BY` sorts the selected result column; rows/groups are bounded to 4096 records per query.

## Sample pipeline

`Samples/sales.sql` filters and aggregates revenue by region, applies HAVING/ORDER BY/LIMIT, and writes CSV to stdout. `Samples/sales.generated.c` is the generated, runtime-composed C11 sample. Compile it with MSVC (`cl /nologo /std:c11 /W4 /WX /TC .\Samples\sales.generated.c /Fe:sales.exe`) or Clang/GCC (`-std=c11 -Wall -Wextra -Werror`), then pipe the fixture into it (PowerShell: `Get-Content .\Samples\sales.csv | .\sales.exe`; cmd: `type Samples\sales.csv | sales.exe`). The SQL pipeline reads stdin and leaves it open.

Syntax errors throw `LanguageSyntaxException` with a one-based source line and column. The core exposes completion words and syntax-highlighting rules through `ILanguageCore`.
