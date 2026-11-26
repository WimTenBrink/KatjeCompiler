# COBOL Core Manual

The COBOL language core targets a small free-format subset for single-source learning projects. It is not a full COBOL compiler and does not support fixed-column layouts, COPY books, file handling, group items, or arbitrary dialect features.

## Example

```cobol
IDENTIFICATION DIVISION.
PROGRAM-ID. GREETER.
DATA DIVISION.
WORKING-STORAGE SECTION.
01 WS-NAME PIC X(40).
01 WS-COUNT PIC 9(4) VALUE 0.
PROCEDURE DIVISION.
DISPLAY "What is your name? " WITH NO ADVANCING.
ACCEPT WS-NAME.
DISPLAY "Hello, " WS-NAME.
COMPUTE WS-COUNT = 2 + 3 * 4.
DISPLAY "Count: " WS-COUNT.
STOP RUN.
```

Supported features: `.cob` and `.cbl` free-format sources; `IDENTIFICATION DIVISION`, `PROGRAM-ID`, optional `DATA DIVISION`/`WORKING-STORAGE SECTION`, and required `PROCEDURE DIVISION`; elementary `01`/`77` items with `PIC X(n)`, `A(n)`, `9(n)`, `S9(n)`, and `9(n)V9(n)` plus literal `VALUE`; `DISPLAY` with optional `WITH NO ADVANCING`; `ACCEPT`; string/numeric `MOVE`; numeric `COMPUTE`; numeric `ADD`, `SUBTRACT`, `MULTIPLY`, `DIVIDE`; numeric `IF`/`ELSE`/`END-IF`; `STOP RUN`, `GOBACK`, and `CONTINUE`; and `*>` comments.

Arithmetic expressions support numeric literals, declared numeric names, parentheses, and `+ - * /`. Character items use bounded 4096-byte buffers; numeric items use `double`. `DISPLAY` and `ACCEPT` use the shared ConsoleCore so prompts and input work in the IDE terminal. Unsupported syntax produces a diagnostic with line and column. The generated C is built with the project's configured Clang backend.
