# JavaScriptCore

JavaScriptCore is a small procedural JavaScript-to-C11 frontend for KatjeCompiler. It implements `LanguageCore.Abstractions.ILanguageCore`, dispatches `.js` and `.mjs` source, and emits C using the composed static `rb_console_*` runtime for input/output.

The supported subset includes typed-by-inference `var`/`let`/`const`, top-level numeric functions, numeric/string/boolean values, homogeneous initialized arrays, conditionals, loops, switch statements, and console input/output. Object-oriented JavaScript and closures are explicitly diagnosed. See [Manual.md](Manual.md) for syntax and integration details. `Samples/hello.js` is the stdin/stdout example; the sample executable prints its generated C.
