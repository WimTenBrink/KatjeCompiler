# RatforCore

RatforCore is a standalone .NET 10 `ILanguageCore` implementation that translates a documented RATFOR/C-style subset into C11. It provides `.rat`/`.r` extension recognition, completion words, syntax-highlighting rules, source-located syntax diagnostics, and an embedded manual. The frontend is registered in KatjeCompiler and `FacePage.slnx`. See `Manual.md` and the runnable stdin/stdout sample in `Samples/hello.rat` with generated C in `Samples/hello.c`.
