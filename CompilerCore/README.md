# CompilerCore

`CompilerCore` is the compiler-facing composition layer for KatjeCompiler. It depends on `LanguageCore` for language-to-C translators and `RuntimeCore` for runtime modules, centralizes language dispatch and C composition, and exposes the project runtime configuration model. Applications should reference this façade rather than individual language and runtime projects.
