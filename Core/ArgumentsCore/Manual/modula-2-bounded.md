# ArgumentsCore runtime for Modula-2

This reference documents the ArgumentsCore runtime as exposed to the Modula-2 language core ('modula-2-bounded'). Its language-specific names, signatures, generated C mappings, and example are listed below. Runtime helpers are included only when referenced by the program.

When referenced by a language with an ArgumentsCore binding, the runtime exposes `rb_args_count()`, `rb_args_get(index)`, `rb_args_has_flag(flag)`, `rb_args_option(name, default_value)`, and `rb_env_get(name)`. Index zero is the first user argument; the executable name is excluded. Arguments and environment values are borrowed, read-only strings valid for the process lifetime. `rb_args_option` accepts `--name=value`, `--name value`, and names with or without the leading `--`. The compiler initializes the API from the generated program's `main` entry point when an argument or environment helper is used.

The `rb_args_init(argc, argv)` function is also available for C programs with a custom entry point. Argument strings are provided by the operating system and should be treated as untrusted input. See [native-language examples](../../RuntimeCore/LanguageExamples.md#argumentscore) for BASIC, Pascal, PL/M, Modula-2, RATFOR, and C syntax.
