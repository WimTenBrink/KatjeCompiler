# Tcl procedural C11 subset

`TclCore` implements `ILanguageCore` with extension dispatch metadata `Id = tcl-procedural-c11` and source extension `.tcl`. It translates a bounded, command-based Tcl subset to C11.

## Supported commands

- `set name value` stores values as strings. Values may be words, quoted/braced strings, variables, `[expr {...}]`, `[string ...]`, or `[procedure arguments]`.
- `puts ?-nonewline? ?stdout? value` writes text to standard output. The shared console write helper flushes immediately; `puts` adds a newline unless `-nonewline` is specified.
- `gets ?stdin? variableName` reads one bounded line through `rb_console_read_line` and stores it in the named variable. End-of-file assigns an empty string.
- `expr {expression}` evaluates arithmetic, comparison, and logical expressions; use `[expr {...}]` when the result is needed as a value. Variables are converted from their string representation for numeric operations. Operators include `+ - * / %`, comparisons, `and`, `or`, and `not`.
- `if {condition} {body} ?elseif {condition} {body} ...? ?else {body}?`, `while {condition} {body}`, `for {start} {test} {next} {body}`, and `foreach variable {literal list} {body}`.
- Top-level `proc name {parameters} {body}` declarations, `return ?value?`, `break`, and `continue`. Procedure parameters, variables, and results are strings; procedures use bounded call frames.
- `[string ...]` and the `string` command support `length`, `equal`, `compare`, `first`, `last`, `index`, `range`, `tolower`, `toupper`, `trim`, `trimleft`, and `trimright` (whitespace trimming).
- Commands end at newline or semicolon. Comments begin with `#`.

## Runtime bounds and composition

Generated C uses a fixed 256-frame procedure stack, a 65,536-byte string arena, and a 4,096-byte input buffer. Exhausting the stack or arena reports an error through the shared console helpers and exits with a failure status. Input and output use `rb_console_read_line`, `rb_console_write_text`, and `rb_console_newline`; these declarations match the composed Console runtime, whose output helpers flush immediately. No direct standard-input or standard-output calls are generated for Tcl commands.

## Deliberate limits

This is not a Tcl interpreter. Lists are simple braced whitespace-separated words; arrays, dictionaries, namespaces, `global`/`upvar`, file/socket commands, `eval`, `source`, arbitrary command substitution, and general interpolation within quoted strings are unsupported. Procedures are top-level and are not closures. Loop bodies and expressions must be braced, procedure arguments use the declared arity, and unsupported commands are rejected.

## Sample

`Samples/hello.tcl` demonstrates standard input/output, a procedure, `while`, `for`, `foreach`, `elseif`/`else`, and a string subcommand. `Samples/hello.generated.c` is runtime-composed C11. From the repository root, compile and run it with MSVC:

```powershell
cl /nologo /std:c11 /W4 /WX /Fe:TclCore\Samples\hello.exe TclCore\Samples\hello.generated.c
'5' | .\TclCore\Samples\hello.exe
```

A host can also translate the source with `new TclLanguageCore().GenerateC(source)` and compose the shared Console runtime.
