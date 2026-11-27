# RandomCore runtime for Modula-2

This reference documents the RandomCore runtime as exposed to the Modula-2 language core ('modula-2-bounded'). Its language-specific names, signatures, generated C mappings, and example are listed below. Runtime helpers are included only when referenced by the program.

The `random` runtime provides a portable PCG32 pseudo-random generator with explicit seeding and shared synchronized state. `RANDOM_RANGE(min, max)` returns an unbiased inclusive signed 32-bit value (zero when `min > max`); `RANDOM_UINT32()` returns a 32-bit random word; and `RANDOM_REAL()` returns a double in `[0, 1)`. Reproducible sequences require the same seed and call order. Concurrent calls may interleave draws.

## Native methods

C uses `rb_random_seed`, `rb_random_u32`, `rb_random_range`, and `rb_random_real`. BASIC, Pascal, PL/M, Modula-2, and RATFOR expose the corresponding `RANDOM_SEED`, `RANDOM_UINT32`, `RANDOM_RANGE`, and `RANDOM_REAL` names or language-specific casing.

## Example

```c
rb_random_seed(42);
uint32_t sample = rb_random_u32();
int32_t roll = rb_random_range(1, 6);
double fraction = rb_random_real();
```

Seed before drawing when deterministic behavior is needed. The generator is intended for simulation and general-purpose random values, not cryptographic security.
