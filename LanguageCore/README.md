# LanguageCore

`LanguageCore` aggregates the supported language frontends and centralizes extension-to-language dispatch. Each translator remains implemented in its language-specific project and emits C for `CompilerCore` to compose with selected runtime modules. Lua (`.lua`) and Rexx (`.rexx`, `.rex`, `.rx`) have bounded procedural C11-translated subsets; consult their Core manuals for supported syntax and limitations.
