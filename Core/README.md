# KatjeCompiler generated-program Core libraries

Core libraries are runtime code generators, separate from language translators. Solution folders divide projects under `Core/Language/` and `Core/Runtime/`. `LanguageCore` and `RuntimeCore` are the merged contract/registry/composer libraries; there are no separate `LanguageCore.Abstractions` or `RuntimeCore.Abstractions` projects. Each individual `ILanguageCore` or `IRuntimeCore` implementation is in its own assembly. `CompilerCore` composes the implementations into generated C and exposes runtime language bindings to KatjeCompiler. Applications should reference `CompilerCore` instead of individual language and runtime projects. Runtime binding keys determine language support, and all supported runtime APIs are automatically available; generated C includes only referenced features.

| Project | Runtime APIs | Dependencies |
|---|---|---|
| `MathCore` | Trigonometry, square root, powers, logs, rounding, min/max, hypot, angle conversion | C math library |
| `ConsoleCore` | Text/number output, newline, token/line and numeric input | C standard library |
| `GraphicsCore` | Fixed-size screen, bottom-left coordinates, palette, origin, pixels, lines, BMP, and 8-bit PNG | SDL2 |
| `AudioCore` | Tone beeps, synchronous MIDI format-0/1 playback, and MIDI format-0 file generation | SDL2 audio; built-in sine synthesizer |
| `ChartCore` | Line, bar, and column charts with axes, ticks, legends, and PNG export | GraphicsCore at generated-C symbol level; no project dependency |
| `EventCore` | SDL system, window, keyboard, and mouse events with polling, waiting, and callbacks | GraphicsCore at generated-C symbol level; SDL2; no project dependency |
| `KeyboardCore` | Key state, indefinite key wait, and text input | EventCore at generated-C symbol level; SDL2; no project dependency |
| `MouseCore` | Bottom-left mouse position, button state, cursor visibility, and pointer positioning | EventCore at generated-C symbol level; SDL2; no project dependency |
| `SysInfoCore` | OS/version, host, CPU, memory, IPv4 interface, and disk-root information | Windows/Linux system APIs |
| `DiskCore` | Disk roots and handle-based wildcard file/folder searches with attribute filters | Windows/Linux filesystem APIs |
| `NetworkCore` | TCP/UDP client communication with socket timeouts and error reporting | Windows Winsock / Linux sockets |
| `SerialCore` | Serial-port discovery, baud configuration, and bounded text read/write | Windows serial API / Linux termios |
| `SQLiteCore` | Open, execute SQL, query rows, close | Official `sqlite3.c` amalgamation supplied by the user |
| `FileCore` | Channel open/close, line read, text write, EOF | C standard library |
| `ArgumentsCore` | Argument count/access, flag and option lookup, environment values, generated-entry initialization | C standard library |
| `CsvCore` | RFC-4180 CSV/TSV parsing and escaped field output | C standard library |
| `JsonCore` | Bounded JSON file input/output, nested object-path reads, string escaping, streaming object output | C standard library |
| `DateTimeCore` | Epoch and ISO-8601 time, local/UTC formatting, sleep, high-resolution elapsed timer | C standard library / platform APIs |
| `CryptoCore` | Base64, hex, SHA-1/SHA-224/SHA-256, CRC-32 and FNV-1a | C standard library |
| `IntegersCore` | Signed/unsigned 64-bit parsing and formatting | C standard library |
| `FloatingPointCore` | Validated double parsing and formatting | C standard library |
| `BooleansCore` | Boolean parsing and stable formatting | C standard library |
| `StringsCore` | Bounded string length, copy, concatenation, equality | C standard library |
| `RegexCore` | Anchored prefix matching and literal substring search | C standard library |
| `RandomCore` | Seedable PCG32 integer and real values | C11 atomics and fixed-width integer types |

Runtime API identifiers are declared in each core's definition and its `IRuntimeCore.LanguageBindings` dictionary. The dictionary maps a language ID to a binding factory; each binding exposes methods and data types in separate name-keyed dictionaries. Method/type metadata includes descriptions, overload signatures, parameter names/types/optionality, optional return types, generated-C mappings, and feature-specific C emitters. Core dependencies are resolved before code generation; unknown IDs, dependency cycles, invalid target/mode values, and missing SQLite source fail explicitly. CompilerCore requests only referenced features and their transitive helper dependencies; includes are deduplicated. Windows uses the static CRT and MSVC COMDAT/LTCG size optimizations; Windows-hosted Linux builds use WSL Clang with static linking and section garbage collection. When SQLite is selected, its amalgamation and header are compiled into the executable with trimming defines; SQLite is not compiled for other programs. Graphics builds link SDL2.

Runtime-specific language bindings record native member names, signatures, generated-C API names, and generated C types for every supported language. The [RuntimeCore API inventory](RuntimeCore/README.md) is authoritative; [LanguageExamples.md](RuntimeCore/LanguageExamples.md) and [ExamplesByLanguage.md](RuntimeCore/ExamplesByLanguage.md) provide usage examples. BASIC/Pascal expose language-specific number, boolean, string, math, and date-time mappings; Modula-2 maps MathLib0; PL/M/Modula-2/RATFOR map bounded JSON and crypto intrinsics; and procedural frontends map native console statements. C-only runtimes remain unavailable in other languages unless their binding is added. SQLCore's data pipeline remains independent of SQLiteCore.

## Future runtime-core candidates

| Candidate | Additional C dependency | Why it fits and design boundaries |
|---|---|---|
| `CollectionsCore` | C standard library or small internal containers | Useful across console and graphics programs; define bounded capacity, ownership, key/value lifetime, iteration, and failure behavior. |
| `CompressionCore` | zlib; optionally libarchive for ZIP | Practical for project assets and data files; start with bounded ZIP/DEFLATE operations and guard against oversized output and archive traversal. |
| `ImageCore` | stb_image/stb_image_write, or libpng and libjpeg-turbo | Enable PNG/JPEG loading and saving for graphics projects; define pixel ownership, supported formats, bounds, and memory limits. GraphicsCore currently only reads BMP and writes indexed PNG. |
| `XmlCore` | expat or libxml2 | Useful for configuration and interchange formats; disable external entities and bound document size, nesting, and expansion. |
| `ProcessCore` | POSIX or Windows process APIs | Run helper tools and capture output; define argument quoting, environment, exit status, cancellation, and resource cleanup. |
| `UuidCore` | platform APIs or a small RFC 9562 implementation | Provide identifiers for files and records; distinguish random UUID generation from cryptographic guarantees and validate parsing/formatting. |
| `ConfigurationCore` | C standard library | A small INI reader/writer suits desktop/console settings without introducing a large dependency; define duplicate keys, escaping, and size limits. |
| `HttpCore` | libcurl | Extend the existing TCP/UDP NetworkCore with ordinary HTTP(S) requests; keep TLS verification enabled and bound response sizes/timeouts. |

Keep these modules separate from language translators so every supported language can share the same semantics. Dependencies should remain optional and have explicit Windows/Linux setup and failure behavior.

`ExtendedLanguageCores` now registers bounded starter dialects for Scheme, Smalltalk, Oberon, Modula-3, Simula, Ada, Eiffel, OCaml, Haskell, Erlang, Elixir, D, Nim, Crystal, Ruby, J, APL, K, Prolog, Genie, Befunge-93, and Brainfuck. These are deliberately limited, C-translated learning subsets rather than full implementations; most currently cover literal console output, while D also demonstrates classes/interfaces and Befunge-93/Brainfuck have bounded interpreters translated to C. The shared `CObjectModelEmitter` gives frontend authors C struct/class storage, methods, interface adapters, and virtual dispatch for adding object-oriented syntax to language frontends. Future language candidates still include Logo, V, Seed7, Red/Rebol, Euphoria, Icon/SNOBOL4, and BETA.
