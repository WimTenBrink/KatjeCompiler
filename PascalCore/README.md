# PascalCore

PascalCore implements KatjeCompiler's documented classic Pascal subset through the shared `ILanguageCore` contract. It provides `.pas` source metadata, highlighting and completion rules, the embedded Markdown reference, and translation of supported Pascal syntax into C11.

Generated C is compiled by Clang; no Pascal compiler is invoked. Math operations map to MathCore, and `READ`/`READLN` plus `WRITE`/`WRITELN` map to ConsoleCore. Pascal output supports field widths and numeric decimal precision (`value:width:precision`). Unsupported syntax fails with a source-position diagnostic. See [Manual.md](Manual.md) for the dialect boundaries and syntax.
