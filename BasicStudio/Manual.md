# KatjeCompiler Studio Manual

## Create and edit a program

Choose **File > New Programming Project** and enter a project name and language. Optionally enter an AI prompt; after creating the source file, the IDE submits that request with the selected language rules and opens the AI Answer page when the response arrives. The provider, model, and named key used are saved as the AI defaults for reuse. The name becomes the project folder and source filename. If that name already exists, KatjeCompiler creates the next available numbered name (for example, `Math-1`) rather than overwriting the existing project. Choose **File > Open Existing Project** or the **Open Project** toolbar button to browse supported projects grouped by language. Projects are created under the configurable workspace root (default `D:\KatjeCompiler`) with this structure:

```text
<root>\<project>\src\<project>.bas, .c, or .pas
<root>\<project>\src\<project>.c (generated from BASIC when applicable)
<root>\<project>\obj\<project>.obj (Windows) or .o (WSL/Linux)
<root>\<project>\bin\Windows\<project>.exe
<root>\<project>\bin\Linux\<project>
<root>\<project>\backups\<project>-<timestamp>.bak
<root>\<project>\katjecompiler-project.json (per-project target)
```

On startup, the IDE reopens supported source projects that were open in the previous session. Missing or unreadable session entries are skipped and logged without interrupting startup. Each source project document has a **Project Files** tab that displays the complete project directory tree, including nested source, generated, configuration, and asset files. The file index runs as a cancellable Background Task; use **Refresh** or press **F5** to rescan. The shared Folder Browser also refreshes its drive/folder tree and selected listing with its **Refresh** button or **F5**; the File Browser refreshes its current listing with **Refresh** or **F5**. Double-click a file or select it and press Enter to open it in a separate MDI document with its matching viewer. Opening the document's current source file returns to its Source page. Open an existing `.bas` file to import a copy into its named workspace. Source backups are made every five minutes while there are unsaved edits and before an existing project source is overwritten or rebuilt. Save As names or selects the managed project by the chosen `.bas` filename. The editor supports numbered and unnumbered BASIC, colon-separated statements, strings, arithmetic, control flow, graphics, and the documented math functions described in `BASIC_SPEC.md`. Use **Renumber** or **KatjeCompiler > Renumber BASIC Lines** to number each non-empty line in ascending multiples of ten. **Format** trims trailing whitespace. Press **Ctrl+Space** for BASIC keyword and intrinsic completion. **AI Help** opens a project assistant with read-only language instructions and source context, separate user input, and structured `text`/`code` output. Review the answer and proposed source on its **AI Answer** tab, then choose **Approve and replace IDE code** to apply it. The project source is only changed after approval; a response based on stale source is not applied. Requests and raw responses are logged and saved under the project folder in timestamped JSON files (`yyyy-MM-dd-HH-mm-ss.json`, with a numeric suffix if needed). **AutoFix** is available for languages translated to C: it checks source-to-C translation, sends the source and conversion error to the project AI assistant, and enables approval only if the proposed replacement translates successfully. It does not repair native C compiler or linker failures, and source changes only after explicit approval.


The new-project dialog lists every language core: **BASIC (.bas)**, **C (.c)**, **Classic Pascal (.pas)**, **Fortran 77 (.f77/.f)**, **ALGOL 60 (.alg)**, **Forth (.4th/.forth)**, **B (.b)**, **BCPL (.bcpl)**, **AWK (.awk)**, **Lisp (.lisp/.lsp)**, **COBOL (.cob/.cbl)**, **SQL (.sql)**, **PL/M (.plm)**, **Modula-2 (.mod)**, **RATFOR (.rat/.r)**, **procedural JavaScript (.js/.mjs)**, **Lua (.lua)**, **Rexx (.rexx/.rex/.rx)**, and **Tcl (.tcl)**. Lua and Rexx implement documented procedural subsets rather than full language runtimes. Each language has its own reusable Core library
with a manual, completion, highlighting, and a C11 translation or pass-through. Several classic languages implement deliberately bounded single-source dialects; see each language reference for supported statements and exclusions. C11 passes through the C Core unchanged; the other compiled languages translate to C and build with Clang. Every language editor includes a formatted, syntax-highlighted, read-only **Generated C** page with line numbers. Use **AI Help** to open the project assistant: system instructions and existing code are separate read-only context, while your request is entered independently. The AI returns a JSON response with `text` and `code`; each provider attempt can run for up to five minutes, and task cancellation remains available throughout. Review both and explicitly approve before the code field can replace editor contents. Each request and response is logged and saved in the project folder as a timestamped JSON file. Use **Ctrl+Space** for core-provided completion, the colorized editor for syntax highlighting, **Format** for basic indentation, and **Format on save** when desired. Pascal formatting indents declarations and balances nested `begin`/`end`, `record`, `case`, and `repeat`/`until` blocks. Editors show the caret position as **(X,Y)** in the status bar. **F7** saves the current source before building; syntax and compiler diagnostics appear in a navigable error document, and choosing a diagnostic highlights its reported line in the source or Generated C view. Each project's **Target** control selects Windows or Linux; Linux requires a selected WSL distribution.

## Run, step, generate, and compile

Use **F5** to run the interpreter, **F10** to execute a step, and **F7** to generate C11 and compile it. With Clang, each successful build also writes target assembly beside the generated C as a `.s` file; SQLite projects write an additional `.sqlite.s` file. Build Output lists the exact paths. Generated C starts with a comment naming the source file. MSVC `cl.exe` builds do not generate this Clang assembly output. Every source editor has a **Generated C** page; BASIC also exposes **Show Generated C** and refreshes the preview during builds. The project **Setup** tab is available for both new and existing projects. It displays runtime libraries with a description and selection checkbox; libraries without a native binding for the selected source language are disabled and cleared. Selections remain optional and are saved with **Save Setup**. Disabling a runtime library does not get overridden by language defaults; if generated source requires a disabled library, the compiler reports which library to enable. The page also offers 320×200, 640×480, 800×600, 1024×768, 1280×720, and 1920×1080 graphics presets plus custom dimensions.
Graphics uses an 8-bit indexed framebuffer and a 256-entry palette. Runtime modules are composed into generated C before compilation. Graphics requires SDL2 development files; download the current SDL2 development package from the [official SDL releases](https://github.com/libsdl-org/SDL/releases/latest). To use SQLite, download `sqlite-amalgamation-<version>.zip` from [sqlite.org/download.html](https://sqlite.org/download.html), extract `sqlite3.c`, and select that file in the project's **Setup** tab; deselect the SQLite runtime library when the project does not need it. Generated C goes into `src`, intermediate object files into `obj`, and executables into `bin\\Windows` or `bin\\Linux` according to the project's target. **Run compiled** opens the shared interactive Terminal document for BASIC, C, and Pascal console programs. Output and errors stream live in the terminal; console writes are flushed so prompts appear before input is requested. Type input directly at the end of the output and press Enter to send it to the program. Use **Stop** to terminate a running process. The terminal remains open after the program exits so its output can be reviewed, and a completion message below the console shows that the program ended and its exit code. The shared **Background Tasks** document automatically scrolls to each newly added task. Each project's **Target** control determines whether the executable is built for Windows or Linux; Linux executables run inside the configured WSL distribution. **Tools > Compiler & Language Settings** sets the default platform for new projects and configures Clang, target triple, sysroot, SDL2 paths, workspace root, and WSL settings. Existing projects keep their own target; Linux requires a selected WSL distribution. If no compiler is configured, KatjeCompiler searches for Clang and then the Visual Studio C compiler on Windows. The Visual Studio fallback builds Windows-native console programs; use Clang for graphics and cross-compilation. Language-specific references are available from **Help** and are loaded from their Core libraries.

### Install LLVM Clang on Windows

1. Download the official LLVM Windows x64 installer from the [LLVM project GitHub releases](https://github.com/llvm/llvm-project/releases/latest). Choose the **Windows x64 installer** (`LLVM-*-win64.msi`), not a source archive.
2. Run the MSI installer. If it offers to add LLVM to `PATH`, enable that option. Otherwise, add the install's `bin` folder (normally `C:\Program Files\LLVM\bin`) to your Windows `PATH`.
3. Close and reopen KatjeCompiler (and Visual Studio, if it launched the app) so the updated `PATH` is loaded. Alternatively, set **Tools > Compiler & Language Settings > Compiler executable** to the full path of `clang.exe`.
4. Open a BASIC program and press **F7**. The first compilation verifies that Clang can build a native program.

### Install LLVM Clang on Linux

- Debian or Ubuntu: run `sudo apt update` followed by `sudo apt install clang`.
- Fedora: run `sudo dnf install clang`.
- Verify the installation with `clang --version`, then compile on that Linux system with KatjeCompiler's C compiler driver or another client of `BasicCore`.

KatjeCompiler Studio itself is a Windows WinForms application; the generated C and `BasicCore` are portable. Cross-compiling from Windows to Linux still requires the Linux target sysroot and linker as described below.

A Visual Studio C compiler (`cl.exe`) is installed on the development machine; KatjeCompiler can discover it and initialize the Visual Studio x64 compiler environment automatically. The Visual Studio C++ build tools workload must be installed. `cl.exe` produces Windows binaries only and currently supports non-graphics programs in KatjeCompiler.

### Cross-compilation

LLVM Clang supports many target architectures, but there is no single compiler download that includes every operating system's SDK and runtime. In **Compiler & Language Settings**, enter a target triple (for example, `x86_64-unknown-linux-gnu`) and the matching sysroot. The target also needs its linker/binutils, C runtime and system libraries; graphics targets additionally need SDL2 headers and libraries built for that target. The output executable suffix follows the target. An executable must be run on a compatible target OS/architecture. Apple's targets require Apple SDKs and are not provided by the Windows LLVM installer.

Graphics programs require SDL2 development libraries. Set the SDL2 include and library directories in **Compiler & Language Settings**, or set `SDL2_INCLUDE_DIR` and `SDL2_LIB_DIR` in the environment.

### Build and run Linux programs with WSL

1. Install WSL and one or more Linux distributions. In Windows, check installed distributions with `wsl --list --quiet`.
2. In the distribution you want to use, install Clang and the required development libraries. For Ubuntu, run `sudo apt update` and `sudo apt install clang`; for graphics programs also install the SDL2 development package (`sudo apt install libsdl2-dev`).
3. Open **Tools > Compiler & Language Settings > Project & WSL**, choose the default platform for new projects, refresh the distribution list, select the distribution, and save settings. The compiler command defaults to `clang`; change it if your Linux compiler has another name or path.
4. Create/open a named project, set its **Target** to **Linux**, and press **F7**. The generated C and object are compiled through WSL into `bin\\Linux`. Choose **Run compiled** to run it in the selected distribution.

The project root is configurable in the same settings tab. Windows drives are mapped to their standard WSL mount paths (for example `D:\KatjeCompiler` to `/mnt/d/KatjeCompiler`). The selected distribution must be running/configured and contain the required compiler and libraries; KatjeCompiler reports missing tools instead of silently falling back to Windows compilation. If WSL prints `execvpe(clang) failed: No such file or directory`, `clang` is not installed in that distribution or is not available on its `PATH`; install it with `sudo apt update && sudo apt install clang`, or configure **WSL compiler executable** to a valid Linux executable path. A separate `Processing /etc/fstab with mount -a failed` warning means one or more configured Linux mounts failed during WSL startup; inspect and correct the relevant `/etc/fstab` entry inside that distribution. Fixing the mount warning does not by itself install Clang.

### Commit project changes with Git

Choose **Tools > Git Commit** or the **Git Commit** toolbar button. Browse to a local repository, refresh the changed-file list, select the paths to include, and enter a commit message. **Commit selected** creates a local commit only; it does not push. Git for Windows must be installed and `git.exe` available on `PATH`.

### Language Core design and supported dialects

Every source language has an independent Core project implementing `ILanguageCore`. The extension registry lets the project creator, source picker, editor, language references, and compiler resolve the same implementation. For languages that translate, the Core separates lexing, parsing, syntax-tree definitions, and C code generation so syntax errors can be reported before a native compiler is invoked. C is a pass-through; BASIC also includes an interpreter and its runtime-specific functionality, which is why `BasicCore` has additional subsystems.

Additional Runtime Core implementations could add more capabilities to all suitable language frontends. Candidate modules and representative C dependencies include:

| Candidate Runtime Core | Purpose | Additional C library or platform API |
|---|---|---|
| Regular Expression | Search, replace, captures, and bounded matching | PCRE2, or POSIX `regcomp`/`regexec` where available |
| Collections | Bounded arrays, vectors, queues, sets, lists, and maps | C standard library; optional custom allocators |
| Random | Seedable random values and reproducible generators | C standard library; optional PCG or libdivide internals |
| String | UTF-8 validation, Unicode case conversion, and normalization | ICU or UTF-8 helpers such as utf8proc |
| Compression | Deflate/gzip/zlib/ZIP and optional archive extraction | zlib and, if ZIP/TAR support is included, libarchive |
| Image | PNG/JPEG decoding and encoding | libpng, libjpeg-turbo, or stb single-header libraries |
| Audio | Audio loading, mixing, playback, and capture | SDL_mixer, SDL_audio, or libsndfile |
| XML | Parsing and serializing XML documents | libxml2 or expat |
| Network | HTTP(S), DNS, sockets, and transfer support | libcurl for HTTP plus a TLS library such as OpenSSL or wolfSSL |
| TLS | Certificate, encryption, signing, and secure transport primitives | OpenSSL, LibreSSL, BoringSSL, or wolfSSL |
| Process | Launch, wait, redirect, environment, and exit-code support | POSIX `fork`/`exec`/`waitpid` or Windows process APIs |
| Threading | Worker queues, mutexes, atomics, and synchronization | POSIX pthreads or Windows threading APIs; C11 atomics/mutexes |
| UUID | Generate and parse identifier values | libuuid or platform APIs |

Candidate dependencies should remain optional and report a clear install/setup error when selected. Runtime APIs should have explicit cancellation, buffer ownership, target-OS, and Unicode behavior before a Core is enabled.

Additional language cores that could be useful, despite being less common or deliberately esoteric, include Scheme or Racket (functional/lisp), Logo (turtle education), Smalltalk (object-oriented), Oberon and Component Pascal (systems and teaching), Modula-3 (modular systems), Simula (prototype of object-oriented languages), Ada (strong static typing), Eiffel (design by contract), OCaml and F# (functional type systems), Haskell (pure functional), Erlang (concurrency), Elixir (BEAM programs), D and Nim (systems languages), Crystal (Ruby-style compiled programs), V (small systems language), Seed7 (extensible syntax), Red/Rebol (data and DSLs), Euphoria (portable scripting), J and APL (array languages), K (compact array language), Icon and SNOBOL4 (string processing), Forth variants such as Chuck or Joy (stack-based alternatives), Prolog (logic programming), BETA (pattern-based object orientation), Genie (C/GObject convenience), and Befunge or brainfuck (educational/esoteric stacks). Each future Core should ship one bounded dialect, a Markdown manual, syntax support, examples, and a C or C11 translation strategy.

Fortran 77, ALGOL 60, Forth, B, BCPL, AWK, Lisp, COBOL, extended SQL, PL/M, Modula-2, RATFOR, procedural JavaScript, Lua, Rexx, and Tcl support documented, bounded single-source dialects rather than full compatibility. Consult **Help > Language References** for each exact grammar and limitations. The language API and source projects are included in the solution and referenced by KatjeCompiler Studio. The selectable runtime modules include command-line arguments (`rb_args_count`, `rb_args_get`), JSON input/output and scalar access (`rb_json_*`), epoch/ISO-8601 date-time functions (`rb_datetime_*`), Base64/hex/SHA-1/SHA-256/CRC32 utilities (`rb_crypto_*`), checked integer and floating-point conversion, boolean and string helpers, bounded regular-expression search, and the existing math, console, graphics, SQLite, CSV, and file APIs. C-only APIs are disabled for other project languages. See each linked Core manual for buffer contracts and limitations.

## Project examples, transpilation, and file refresh

The **New Programming Project** dialog has an **Examples** page with a language dropdown, example names, descriptions, and a read-only source preview. Select an example and choose **Use selected example on Project page**; creating the project writes the selected source into its new source file and enables any runtime cores required by that example. A useful example source collection is [Hello World Collection](http://helloworldcollection.de/) (note that this website is not secure and uses plain HTTP); it has "Hello, World" programs in many languages. [Rosetta Code](https://rosettacode.org/) provides additional coding examples across many languages and can supply more advanced examples once a language Core is implemented. The example catalog is stored as `%APPDATA%\Katje\KatjeCompiler\language-examples.json`. KatjeCompiler creates this JSON file with supported starter examples on first use and appends new built-in examples once per catalog update without replacing saved entries; later catalog edits, including removing entries, are retained. Each record specifies a language ID, source extension, name, description, required runtime core IDs, and source text. Unsupported language/core references and duplicate example names are reported rather than silently ignored.

In source documents, **Transpile** saves the source, generates and formats the project C file, and updates the Generated C page without invoking the native compiler. **Compile (F7)** continues to generate C and build the executable. In a project's **Project Files** tab, choose **Refresh** or press **F5** to rescan the project folder; F5 elsewhere retains its document-specific behavior.

## Browser features

The application retains the Browser workspace, including local and network file browsing, web sessions and WebView2, shared favorites and history, privacy analysis, and AI-assisted chat. Browser tasks and provider settings are available from the Browser and Tools menus.

## Data locations

KatjeCompiler settings, logs, and compiler output use the per-user application data folder under `%LOCALAPPDATA%\Katje\KatjeCompiler`; the editable language example catalog is under `%APPDATA%\Katje\KatjeCompiler`. Web session storage is handled by the shared Browser services.

Copyright © 2026 Knowledge And Technology Joyfully Engaged (Katje).
