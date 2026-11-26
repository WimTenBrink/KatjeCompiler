# TclCore

A bounded, string-backed procedural Tcl subset for KatjeCompiler. It implements `LanguageCore.Abstractions.ILanguageCore`, dispatches `.tcl` files, and translates commands to C11 using the shared `rb_console_*` input/output helpers. It supports assignments, console I/O, expressions, conditionals, loops, procedures, returns, and common string subcommands. See [Manual.md](Manual.md) for syntax, fixed runtime limits, and composition requirements.
