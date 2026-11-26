# Candidate language cores

The language-core contract translates a documented single-file dialect to C and supplies its manual, highlighting rules, completion words, and diagnostics. Suggested order is based on dialect clarity and how well a bounded translator can target the current runtime APIs.

1. **Forth** — a small standard such as Forth-79 or a deliberately documented Forth-83 subset; natural fit for a compact stack-machine translator.
2. **AWK** — a single-file, record-oriented subset; define input-record semantics and associative arrays before implementation.
3. **BCPL** — classic language with simple block and expression syntax; explicitly define word-size and runtime behavior.
4. **B** — historically important but less portable semantics; define integer and memory-model constraints.
5. **ALGOL 60** — valuable teaching language, but name and scope a well-defined subset because full ALGOL 60 syntax and call-by-name semantics are substantial.
6. **Fortran 77** — fixed-form source is a distinct, testable dialect; prioritize numeric and array semantics.
7. **Lisp** — choose a concrete dialect (for example a small Scheme-like subset); specify proper tail calls, lists, and garbage collection before promising compatibility.
8. **COBOL** — useful classic business language, but fixed-format parsing and records make it a larger project than the compact expression-oriented translators.

Other plausible single-source additions are Logo (turtle graphics), Oberon-0 (structured teaching subset), and a constrained shell/command language. Every addition should be a substantive implementation with runtime API mappings, tests, and an embedded manual—not a project shell or placeholder.
