# KatjeCompiler Studio — Copilot Build Guide

Finish and verify `dotnet build` succeeds before moving to the next step.

---

## Step 1: Solution Scaffolding & WinForms MDI Shell

**Prompt:**
Look at `#file:Browser.csproj`, the existing MDI WinForms structure in this workspace, and `#file:BASIC_SPEC.md`. Using or copy `Browser.csproj`'s `.NET 10` (`net10.0-windows`), C# 14 configuration, and MDI layout patterns as a template, scaffold a new solution architecture in this folder consisting of:
1. `BasicCore.csproj` — a pure `.NET 10` class library (`net10.0`, no WinForms dependencies) containing folders: `Lexing`, `Syntax`, `Parsing`, `Interpreter`, and `CodeGen`.
2. `KatjeCompiler.csproj` — a `.NET 10` WinForms MDI application (`net10.0-windows`) modeled on `#file:Browser.csproj` that references `BasicCore` and adds a NuGet reference for `Scintilla.NET` (or `FastColoredTextBox`) for syntax-highlighted code editing.

I need all the function of that project to be part of KatjeCompiler.

Do not write the full compiler yet. First create both `.csproj` files, set up the folder structure, and build the `MainForm` MDI container with menus/toolbars for: **New/Open/Save `.bas`**, **View Generated `.c`**, **Debug/Step in Interpreter (`F5`/`F10`)**, and **Compile with Clang (`F7`)**, plus a bottom Output/Build log dock panel and a right-hand Variable Watch panel. Verify that both projects compile with `dotnet build`.

---

## Step 2: Lexer, Unified AST, and `DATA`/`READ`/`RESTORE` Parser (`BasicCore`)

**Prompt:**
Using `#file:BASIC_SPEC.md` as the exact language specification, implement the compiler front-end inside `BasicCore` using C# 14 features (`field`-backed properties, primary constructors, `ReadOnlySpan<char>`):
1. **`Lexing/Lexer.cs`:** Tokenize optional line numbers, `:` statement separators, `REM`/`'` comments, numeric literals (decimal, `&H` hex, `&B` binary), string literals, operators (`=`, `<>`, `<`, `>`, `<=`, `>=`, `^`, `MOD`, `AND`, `OR`, `NOT`), Sinclair string slicing (`A$(start TO end)`), file channel syntax (`#1`..`#16`), and all keywords defined in `#file:BASIC_SPEC.md`.
2. **`Syntax/Ast.cs`:** Create immutable AST records/classes representing all statements, expressions, line-number labels, `UsesGraphics` detection flag, and a `DataEntry` model.
3. **`Parsing/Parser.cs`:** Build a recursive-descent parser that constructs the AST and pre-collects all `DATA` statements across the entire program into a single ordered `DataTable` mapped to their originating line numbers so `RESTORE` and `RESTORE <line>` resolve cleanly.
4. Run `dotnet build` to verify zero errors.

---

## Step 3: Step-by-Step Debugging Interpreter (`BasicCore`)

**Prompt:**
Using `#file:BASIC_SPEC.md`, implement the in-process debugging interpreter inside `BasicCore/Interpreter/`:
1. **`VirtualScreen8Bit.cs`:** Maintain a `byte[640 * 480]` indexed-color framebuffer and a 256-entry `uint[]` ARGB palette (indices `0–7` classic ZX/CGA dark colors, `8–15` bright variants, `16–231` 6×6×6 RGB color cube, `232–255` grayscale ramp). Implement `Cls`, `SetPalette`, `Pset`, `Point`, `Line` (Bresenham), `Draw` (relative), `Box` (outline/filled), `Circle` (Midpoint outline/filled), and `DrawChar8x8` using an embedded 8×8 ASCII ROM bitmap font (`80×60` character grid).
2. **`BasicInterpreter.cs`:** Execute the AST asynchronously with cancellation support. Support `Run()`, `StepInto()`, `Stop()`, breakpoints by line number, `DATA`/`READ`/`RESTORE` pointer tracking, `GOSUB`/`RETURN` call stack (depth 256), `FOR`/`NEXT` and `WHILE`/`WEND` stacks, `DIM` 1D/2D arrays, channel file I/O (`OPEN #1..#16`, `CLOSE`, `PRINT #`, `INPUT #`, `LINE INPUT #`, `EOF`), and all built-in math/string/system functions (`INKEY$`, `TIMER`, `POINT`, `RND`, `LEFT$`, `RIGHT$`, `MID$`, `A$(start TO end)`).
3. Expose events (`OnLineExecuting`, `OnConsoleOutput`, `OnConsoleInputRequested`, `OnScreenUpdated`, `OnStateChanged`) and a read-only snapshot of current variables so the WinForms UI can inspect state live while paused. Run `dotnet build`.

---

## Step 4: Single-File C Code Emitter & Clang Driver (`BasicCore`)

**Prompt:**
Using `#file:BASIC_SPEC.md` (specifically Section 9: C Code Generation Contract), implement `BasicCore/CodeGen/SingleFileCEmitter.cs` and `BasicCore/CodeGen/ClangCompilerDriver.cs`:
1. **`SingleFileCEmitter.cs`:** Walk the AST and emit a **single, self-contained C11 `.c` file** with zero external local headers:
   - Emit all `DATA` items as a static `const BasicDatum __data_pool[]` array with line-offset lookup for `RESTORE` and `RESTORE <line>`.
   - Emit numbered lines as C labels (`L_10:`) for `GOTO`, and an integer return-site stack (`__gosub_stack[256]`) with a `switch (__ret_id)` dispatcher for `GOSUB`/`RETURN`.
   - If `ast.UsesGraphics == false`, emit pure standard C (`<stdio.h>`, `<stdlib.h>`, `<string.h>`, `<math.h>`, `<time.h>`) using ANSI 256-color terminal escape sequences (`\x1b[38;5;%dm` / `\x1b[48;5;%dm`) for `INK`/`PAPER`/