# Bounded Lisp Core Manual

This Core implements an integer-only, single-source Lisp expression dialect. It is intentionally not a complete Common Lisp or Scheme implementation. Names are case-insensitive and semicolon starts a line comment.

## Forms

- Integer atoms, `t` (true), and `nil` (false/zero).
- Arithmetic: variadic `+`, `*`, `-`, and `/`; binary `mod`.
- Comparisons: binary `=`, `<`, `<=`, `>`, and `>=`.
- Control and sequencing: `(if condition then [else])`, `(progn ...)`, `(and ...)`, `(or ...)`, and `(not value)`.
- Global assignment: `(setq name value [name value ...])`. Uninitialized globals start at zero.
- Output: `(print value)` prints an integer and returns it.

Each top-level form is evaluated in order. Unsupported functions, malformed forms, and invalid argument counts produce source-positioned diagnostics. Division by zero and signed division overflow fail explicitly at runtime.

## Example

```lisp
(setq count 5)
(print (+ count (* 2 3)))
(if (> count 3)
    (print 42)
    (print 0))
(print (progn (setq count (- count 1)) count))
```

`GenerateC` emits standalone C11 source. Compile it with a C11 compiler such as Clang or GCC.
