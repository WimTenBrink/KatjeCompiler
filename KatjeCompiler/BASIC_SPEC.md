# KatjeCompiler Language & Runtime Specification (`BASIC_SPEC.md`)

## 1. Program Structure & Lexical Rules
* **Line Numbers:** Optional positive integers (`1` to `65535`) at the start of a line. Required for `GOTO`, `GOSUB`, and `RESTORE <line>` targets.
* **Statement Separator:** `:` allows multiple statements per line (e.g., `10 PRINT "HI": GOTO 10`).
* **Comments:** `REM <text>` or `'<text>` (ignores remainder of line).
* **Case Sensitivity:** Keywords and variable names are **case-insensitive** (normalized to uppercase internally). String literals preserve case.

## 2. Data Types & Variables
* **Numeric (`double` in Interpreter / `double` in C):** Default type for unsuffixed identifiers (`A`, `SCORE`, `X1`).
* **String (`string` in Interpreter / `char*` in C):** Identifiers ending with `$` (`A$`, `NAME$`). Max static buffer per string in C runtime: `1024` bytes.
* **Arrays:** Declared with `DIM A(10)` or `DIM GRID(20, 20)` or `DIM NAMES$(50)`. **1-based indexing** by default (`1..N`), `0` index also allocated for safety.
* **Constants & Literals:** Decimal numbers (`42`, `3.14`), Hex (`&HFF`), Binary (`&B1010`), Double-quoted strings (`"HELLO"`).

## 3. Operators & Precedence (Highest to Lowest)
1. `()` Grouping, Array indexing `A(i)`, String slicing `A$(start TO end)` (1-based inclusive; Sinclair-compatible)
2. Unary `+`, `-`, `NOT`
3. `^` (Exponentiation)
4. `*`, `/`, `MOD`
5. `+` (Addition & String concatenation), `-`
6. `=`, `<>`, `<`, `>`, `<=`, `>=`
7. `AND`
8. `OR`

## 4. Core & Control Flow Statements
| Statement | Syntax | Behavior |
| :--- | :--- | :--- |
| `LET` | `[LET] var = expr` | Assigns value to scalar or array element (`LET` keyword is optional). |
| `DIM` | `DIM var(d1 [, d2])` | Allocates 1D or 2D numeric/string array, zero/empty-initialized. |
| `IF...THEN` | `IF cond THEN stmt [: stmt] [ELSE stmt]` | Single-line conditional execution. If `stmt` is a line number (`THEN 100`), acts as `GOTO 100`. |
| `GOTO` | `GOTO line` | Unconditional jump to target line number. |
| `GOSUB` | `GOSUB line` | Pushes return location onto call stack (max depth 256) and jumps to `line`. |
| `RETURN` | `RETURN` | Pops call stack and resumes execution after matching `GOSUB`. |
| `FOR...NEXT` | `FOR v = start TO end [STEP s] ... NEXT [v]` | Loops from `start` to `end` (default `STEP 1`). |
| `WHILE...WEND` | `WHILE cond ... WEND` | Pre-test loop while `cond <> 0`. |
| `DATA` | `DATA val1, val2, ...` | Compile-time constant list (numbers or strings). Collected globally in source order. |
| `READ` | `READ var1 [, var2, ...]` | Reads next sequential item(s) from global `DATA` pool into variables. |
| `RESTORE` | `RESTORE [line]` | Resets `DATA` pointer to start of program, or first `DATA` item at/after `line`. |
| `PAUSE` | `PAUSE ms` | Suspends execution for `ms` milliseconds (`0` waits for keypress). |
| `END` / `STOP` | `END` or `STOP` | Terminates program execution cleanly. |

## 5. Console & Screen Text I/O
| Statement | Syntax | Behavior |
| :--- | :--- | :--- |
| `PRINT` | `PRINT [expr [; \| ,] ...]` | Prints values. `;` suppresses newline/spacing; `,` advances to next 14-char tab zone. |
| `PRINT AT` | `PRINT AT row, col; expr` | Positions text cursor at `row` (`0..59`), `col` (`0..79`) before printing (Sinclair style). |
| `LOCATE` | `LOCATE row, col` | Moves text cursor to `row` (`0..59`), `col` (`0..79`) (GW-BASIC/QBasic style). |
| `INPUT` | `INPUT ["prompt";] var1 [, var2]` | Displays optional prompt (`? `) and reads user input from console or active graphics window. |
| `CLS` | `CLS` | Clears console screen or fills 640×480 framebuffer with current `PAPER` (background) color. |
| `INK` | `INK c` | Sets foreground text/drawing palette index (`0..255`). |
| `PAPER` | `PAPER c` | Sets background palette index (`0..255`). |
| `COLOR` | `COLOR fg [, bg]` | Combined setter for foreground (`INK`) and optional background (`PAPER`) palette index. |

## 6. 640×480 8-Bit Graphics Commands
*Presence of any command in this section sets `UsesGraphics = true`, activating the 640×480 8-bit framebuffer runtime in both the Interpreter and C Emitter.*

* **Resolution & Grid:** `640 × 480` pixels, `80 × 60` character grid using an embedded `8 × 8` ROM bitmap font.
* **256-Color Palette (`0..255`):**
  * `0–7`: Standard ZX Spectrum / CGA dark colors (0: Black, 1: Blue, 2: Red, 3: Magenta, 4: Green, 5: Cyan, 6: Yellow, 7: White).
  * `8–15`: Bright variants (`BRIGHT 1` equivalents).
  * `16–231`: Standard 6×6×6 RGB color cube.
  * `232–255`: 24-step grayscale ramp.

| Command | Syntax | Behavior |
| :--- | :--- | :--- |
| `SCREEN` | `SCREEN mode` | `0` = Text/Console mode; `1` = 640×480 8-bit Graphics mode (triggers `CLS`). |
| `PALETTE` | `PALETTE idx, r, g, b` | Redefines palette index `idx` (`0..255`) with 8-bit RGB values (`0..255`). |
| `PSET` | `PSET x, y [, c]` | Plots single pixel at `(x, y)` using color `c` (or current `INK`). |
| `PLOT` | `PLOT x, y` | Alias for `PSET x, y` using current `INK` (Sinclair compatibility). |
| `LINE` | `LINE x1, y1, x2, y2 [, c]` | Draws Bresenham line from `(x1, y1)` to `(x2, y2)` in color `c` (or `INK`). |
| `DRAW` | `DRAW dx, dy` | Draws relative line from last plotted coordinate by `(dx, dy)` (Sinclair compatibility). |
| `BOX` | `BOX x1, y1, x2, y2 [, c [, fill]]` | Draws rectangle; if `fill <> 0`, fills interior with color `c`. |
| `CIRCLE` | `CIRCLE x, y, r [, c [, fill]]` | Draws midpoint circle at `(x, y)` with radius `r`; optional fill flag. |

## 7. File I/O (Channel-Based)
Supports channels `#1` through `#16` backed by standard C `FILE*` streams.

| Statement | Syntax | Behavior |
| :--- | :--- | :--- |
| `OPEN` | `OPEN #ch, filename$, mode$` | Opens file on channel `1..16`. `mode$`: `"I"` (read), `"O"` (write/truncate), `"A"` (append). |
| `CLOSE` | `CLOSE #ch` | Flushes and closes channel `ch`. |
| `PRINT #` | `PRINT #ch, expr [; \| ,] ...` | Writes formatted text/numbers to open channel `ch`. |
| `INPUT #` | `INPUT #ch, var1 [, var2, ...]` | Reads comma- or newline-delimited values from channel `ch`. |
| `LINE INPUT #` | `LINE INPUT #ch, var$` | Reads an entire line (up to `\n`) into string variable `var$`. |

## 8. Built-in Functions
* **Math:** `ABS(x)`, `INT(x)`, `SGN(x)`, `SQR(x)`/`SQRT(x)`, `SIN(x)`, `COS(x)`, `TAN(x)`, `ATN(x)`, `ASIN(x)`, `ACOS(x)`, `POWER(base, exponent)`/`POW(base, exponent)`, `LOG(x)`/`LN(x)` (natural logarithm), `LOG10(x)`, `EXP(x)`, `FLOOR(x)`, `CEIL(x)`, `ROUND(x)`, `TRUNC(x)`, and `RND([x])` (returns float in `[0.0, 1.0)`). Trigonometric functions use radians.
* **String:**
  * `LEN(s$)`: Length of string.
  * `LEFT$(s$, n)` / `RIGHT$(s$, n)` / `MID$(s$, start [, len])`: Standard 1-based substrings.
  * `s$(start TO end)`: Sinclair-style 1-based inclusive substring slice.
  * `CHR$(code)` / `ASC(s$)`: ASCII character conversion.
  * `STR$(x)` / `VAL(s$)`: Number-to-string and string-to-number conversion.
* **System & I/O:**
  * `INKEY$`: Non-blocking read of currently pressed key (returns `""` if none).
  * `POINT(x, y)`: Returns palette index (`0..255`) of pixel at `(x, y)`.
  * `EOF(ch)`: Returns `-1` (true) if channel `#ch` is at end-of-file, `0` otherwise.
  * `TIMER`: Seconds elapsed since program start (`double`).

## 9. C Code Generation Contract (`SingleFileCEmitter`)
1. **Single File:** Must emit one `.c` file compiling cleanly with `clang -std=c11` on Windows and Linux.
2. **Line Labels:** Every numbered BASIC line `N` emits label `L_N:` so `GOTO N` compiles to `goto L_N;`.
3. **GOSUB Stack:** Emits `static int __gosub_stack[256]; static int __gosub_sp = 0;` storing return site IDs dispatched via a `switch (__ret_id)` block.
4. **Conditional Runtime:**
   * If `UsesGraphics == false`: `#include <stdio.h>`, `<stdlib.h>`, `<string.h>`, `<math.h>`, `<time.h>`. Uses ANSI escape codes `\x1b[38;5;%dm` / `\x1b[48;5;%dm` for `INK`/`PAPER`.
   * If `UsesGraphics == true`: Embeds the `640x480` framebuffer, `256`-color palette, `8x8` font table, and SDL2 (`#include <SDL2/SDL.h>`) window/texture pump directly in the emitted `.c` file.