# KatjeCompiler document library

This solution-local WinForms library contains KatjeCompiler's file and folder browsers and the document viewers needed for source/text, binary, JSON, and XML files. It intentionally does not include standalone image, audio, or video document types.

Document implementations and file routing remain in the separate `KatjeCompiler.Documents` assembly. Shared WinForms infrastructure is copied into this repository under `SharedLibraries/Desktop.WinForms`; there are no project dependencies on the sibling KatjeShared checkout.
