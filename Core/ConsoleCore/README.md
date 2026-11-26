# ConsoleCore

ConsoleCore is a generated-C runtime module providing shared standard-input and standard-output helpers for language cores and direct C programs. Its stable runtime ID is `console`; it is implemented through `IRuntimeCore` in `RuntimeCore.Abstractions` and depends only on the C standard library.

The module supports text and numeric output, line and token input, numeric parsing, and input-line cleanup. Pascal `READ`/`READLN` and `WRITE`/`WRITELN` translation currently uses these APIs. See [Manual.md](Manual.md) for signatures, behavior, and examples.
