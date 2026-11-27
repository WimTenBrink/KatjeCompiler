# RuntimeCore

`RuntimeCore` contains the platform-neutral `IRuntimeCore` contract, runtime definitions/context, build-plan types, and dependency-aware composer. Individual runtime implementations remain in separate assemblies under `Core/Runtime/`. `RuntimeCore` must not depend on implementation projects. `CompilerCore` references the implementations and composes the selected modules; it must not discover support only by a runtime Core's inverse language list.

Each `IRuntimeCore` implementation is hosted in its own assembly, including Integer, Floating-Point, Boolean, String, and Regular Expression implementations under `Core/Runtime/`. Each language Core exposes `SupportedRuntimeCoreIds`, and Project Setup filters the visible runtime grid from that allowlist. `RuntimeCore.Abstractions` and `LanguageCore.Abstractions` must not exist as separate projects.

## Language/runtime compatibility matrix

| Language core | Supported runtime cores | Added language functions, procedures, and types |
|---|---|---|
| C (`c`) | Math, Console, Graphics, SQLite, File, Arguments, CSV, JSON, Date/Time, Crypto, Integer, Floating Point, Boolean, String, Regular Expression | Native C functions `rb_*` and C types/structures documented by each runtime Core; all C APIs remain available only as generated C bindings. |
| BASIC (`basic`) | Math, Console, Graphics, File, Arguments, JSON, Date/Time, Crypto, Integer, Floating Point, Boolean, String | BASIC intrinsic calls and variables/types are mapped to `rb_*` APIs; graphics/color/palette statements use GraphicsCore and BASIC compatibility runtime behavior. |
| Pascal (`pascal`) | Math, Console, File, Arguments, JSON, Date/Time, Crypto, Integer, Floating Point, Boolean, String | Pascal procedures/functions expose sized integer and floating-point aliases, process exit support, JSON/crypto intrinsics, and string helpers. |
| PL/M (`plm-bounded`) | Math, Console, Arguments, JSON, Date/Time, Crypto, Integer, Floating Point, Boolean, String, Regular Expression | PL/M intrinsics map bounded JSON/crypto/arguments/date-time/math APIs plus `INT64`/`UINT64`, string, boolean, numeric-conversion, and regex helpers; no C-only record or file API is injected. |
| Modula-2 (`modula-2-bounded`) | Math, Console, Arguments, JSON, Date/Time, Crypto, Integer, Floating Point, Boolean, String, Regular Expression | Modules expose MathLib0 and runtime intrinsics plus `INTEGER64`/`CARDINAL64`, string, boolean, numeric-conversion, and regex helpers; C-only SQL/CSV/graphics/file APIs remain excluded. |
| RATFOR (`ratfor-c11`) | Math, Console, Arguments, JSON, Date/Time, Crypto, Integer, Floating Point, Boolean, String, Regular Expression | RATFOR function calls map the shared runtime helpers, including fixed-width integer, floating-point, boolean, string, and regex functions; source uses C-compatible pointers and types. |
| Fortran 77 (`fortran77-bounded`) | Console | Bounded `PRINT`/input and generated C console procedures only; no implicit access to graphics, SQLite, file, JSON, or crypto unless a future binding is documented here. |
| ALGOL 60 (`algol60-bounded`) | Console | Bounded output/input procedures only; no additional user-defined runtime types. |
| Forth (`compact-forth-79`) | Console | Console words are generated into C calls; stack types remain Forth cells and no C struct types are injected. |
| B (`portable-b`) | Console | `PRINT` and input functions map to console helpers; no separate record or collection types. |
| BCPL (`small-bcpl-block`) | Console | Block statements and console procedures only; no C-only runtime types. |
| COBOL (`cobol`) | Console | Bounded DISPLAY/ACCEPT mappings only; no additional runtime record types unless explicitly implemented in the COBOL Core. |
| AWK (`awk-bounded`) | Console, File, Arguments, JSON, Date/Time, Crypto | Pattern/action built-ins may call console/file/arguments helpers and expose JSON/crypto functions in documented bounded forms. |
| Lisp (`lisp-bounded`) | Console | Console I/O expressions only; runtime values remain Lisp atoms/lists; no C-only types. |
| JavaScript (`javascript-procedural-c11`) | Console | Procedural `console.*` mappings only; no DOM, Node.js, graphics, SQLite, or file objects unless a binding is added and recorded here. |
| Lua (`lua-procedural-bounded`) | Console | Procedural Lua subset maps print/input behavior to console helpers; Lua tables/functions remain translated subset types. |
| Rexx (`rexx-procedural-bounded`) | Console | Rexx `SAY`/input mappings only; no C-only types or unlisted runtimes. |
| Tcl (`tcl-procedural-c11`) | Console | Tcl `puts`/gets bindings only; no Tk or C-only data types. |
| SQL (`sql-c11-bounded`) | Console | SQL data pipeline remains independent of SQLiteCore; only console output bindings are allowed for generated C. |

Each runtime assembly exposes `IRuntimeCore.LanguageBindings` as an explicit dictionary keyed by language ID, with each value pointing to that language's binding factory method. Each implementation has a separate, named binding method per supported language; the keys exactly match `SupportedLanguageIds`. Each binding builds method and data-type dictionaries keyed by source name. Method values record overload signatures, parameter names/types/optionality, optional returns, descriptions, generated-C API names, and emitters. Data-type values record source descriptions, generated-C type/declaration mappings, and emitters. These dictionaries are also exposed through `RuntimeCoreDefinition` and `CompilerCore` for the IDE.

`IRuntimeCore.GenerateC(context, languageId, usedFeatureNames)` is feature-selective. CompilerCore identifies referenced runtime methods and types from translated C, calls only their emitters, and each emission session remembers already-emitted methods so a method or shared dependency is included once. Runtime implementations can provide `RuntimeCFeatureDefinition` entries containing feature C code, dependencies, preprocessor directives, includes, global declarations, and type declarations. The emission session groups only the selected sections and their transitive helper dependencies; runtime source templates are not appended wholesale.

Runtime implementations are grouped in the solution folder `/Core/Runtime/`, each in its own assembly and referencing only `RuntimeCore` (plus `Katje.Dependencies` when needed). Language implementations are grouped in `/Core/Language/` and similarly reference only `LanguageCore` (plus `Katje.Dependencies` when needed). Runtime-specific language mapping and C emission belong in the runtime assembly, not in RuntimeCore or CompilerCore. CompilerCore references and registers the available implementations for now; retain self-contained core contracts to allow app-folder discovery later.

## Runtime API and added-type inventory

Names below are the generated-C API names and C data-type mappings. For each supported language/runtime pair in the matrix above, the runtime's language binding records the source-language member name, parameter and return types, optionality, and the corresponding generated-C name. BASIC and Modula-2 bindings use their language-specific aliases where available; the C names remain stable for generated code.

| Runtime | Supported language IDs | Additional types | Functions, procedures, or statements mapped to generated C |
|---|---|---|---|
| Math (`math`) | `basic`, `c`, `pascal`, `modula-2-bounded` | `Double`/`Real`/`REAL` → `double` | `rb_math_abs`, `sin`, `cos`, `tan`, `asin`, `acos`, `atan`, `atan2`, `sqrt`, `power`, `ln`, `log10`, `log2`, `exp`, `floor`, `ceil`, `round`, `trunc`, `sign`, `min`, `max`, `hypot`, `degrees`, `radians` (`rb_math_*`). |
| Console (`console`) | C, Pascal, Fortran 77, ALGOL 60, Forth, B, BCPL, COBOL, PL/M, Modula-2, SQL, RATFOR, JavaScript, Tcl, AWK | Text, integer, real | `rb_console_write_text`, `write_number`, `write_integer`, `write_real`, `newline`, `read_line`, `read_line_value`, `read_number`, `read_token`, `discard_line`. |
| Graphics (`graphics`) | `basic`, `c` | 8-bit palette indices, 32-bit color indices | `rb_graphics_mode`, `init`, `clear`, `set_palette`, `pixel`, `line`, `draw_bmp`, `present`, `wait`, `close`. BASIC aliases include `SCREENMODE`, `GRAPHICSINIT`, `CLS`, `PALETTE`, `PSET`, `LINE`, and `DRAWBMP`. Requires SDL2. |
| SQLite (`sqlite`) | `c` | `sqlite3 *`, SQL text | `rb_sqlite_open`, `exec`, `query`, `close`. Requires the SQLite amalgamation and depends on Console. |
| File (`file`) | `c`, `awk-bounded` | File channel, path/text | `rb_file_open`, `close`, `read_line`, `write_text`, `eof`; AWK members are `open`, `close`, `read`, `write`, and `eof`. |
| Arguments (`arguments`) | BASIC, C, Pascal, PL/M, Modula-2, RATFOR, AWK | String and integer values | `rb_args_init`, `count`, `get`, `has_flag`, `option`, `rb_env_get`; BASIC and Modula-2 aliases are explicit in their bindings. |
| CSV (`csv`) | `c` | Mutable line, delimiter, `char **` fields | `rb_csv_parse`, `rb_csv_write_field`, `rb_csv_write_delimiter`, `rb_csv_write_newline`. |
| JSON (`json`) | BASIC, C, Pascal, PL/M, Modula-2, RATFOR, AWK | JSON text, string, number, boolean | `rb_json_read_file`, `write_file`, `get_string`, `get_number`, `get_boolean`, `encode_string`, `write_string_file`, `load`, `save`, `get_text`, `encode`, `get_string_path`, `get_number_path`, `begin_object`, `kv_string`, `kv_number`, `end_object`. |
| Date/time (`datetime`) | BASIC, C, Pascal, PL/M, Modula-2, RATFOR, AWK | Epoch/elapsed values (`double`), formatted text | `rb_datetime_now`, `format`, `parse_iso8601`, `format_value`, `rb_time_unix`, `iso8601`, `sleep_ms`, `elapsed_ms`. |
| Crypto (`crypto`) | BASIC, C, Pascal, PL/M, Modula-2, RATFOR, AWK | Byte arrays, `uint32_t`, `uint64_t`, encoded text | `rb_crypto_base64_encode/decode`, `hex_encode/decode`, `sha1/sha224/sha256`, `crc32`, text variants, `rb_hash_crc32`, `fnv1a64`, `sha256_hex`, and `rb_base64_encode/decode`. |
| Integer types (`integers`) | BASIC, C, Pascal, PL/M, Modula-2, RATFOR | `int64_t`, `uint64_t`; PL/M `INT64`/`UINT64`; Modula-2 `INTEGER64`/`CARDINAL64` | `rb_integer_parse_i64/u64`, `rb_integer_format_i64/u64`; PL/M and Modula-2 use `PARSE_INT64`, `PARSE_UINT64`, `FORMAT_INT64`, `FORMAT_UINT64`; RATFOR uses those names with C pointer arguments. |
| Floating point (`floating-point`) | BASIC, C, Pascal, PL/M, Modula-2, RATFOR | `double` / `Real` / `REAL` | `rb_float_parse`, `rb_float_format`; PL/M, Modula-2, and RATFOR use `PARSE_REAL` and `FORMAT_REAL`. |
| Boolean (`booleans`) | BASIC, C, Pascal, PL/M, Modula-2, RATFOR | Boolean value represented as C `int`; PL/M uses `INTEGER`, Modula-2 uses `BOOLEAN` | `rb_boolean_parse`, `rb_boolean_format`; PL/M, Modula-2, and RATFOR use `PARSE_BOOLEAN` and `BOOLEAN_TEXT`. |
| String (`strings`) | BASIC, C, Pascal, PL/M, Modula-2, RATFOR | NUL-terminated string mapped to C `char *`; PL/M `BYTE` arrays and Modula-2 `ARRAY OF CHAR` provide buffers | `rb_string_length`, `rb_string_copy`, `rb_string_concat`, `rb_string_equals`; PL/M, Modula-2, and RATFOR use `STRING_LENGTH`, `STRING_COPY`, `STRING_CONCAT`, `STRING_EQUALS`. |
| Regular expressions (`regex`) | C, PL/M, Modula-2, RATFOR | Text and pattern as C strings; result as integer/boolean | `rb_regex_match` and `rb_regex_search`; PL/M, Modula-2, and RATFOR expose `REGEX_MATCH` and `REGEX_SEARCH`. The implementation is a bounded literal/prefix matcher, not a full regex engine. |

See [LanguageExamples.md](LanguageExamples.md) for runtime API examples and [ExamplesByLanguage.md](ExamplesByLanguage.md) for language/source examples.
