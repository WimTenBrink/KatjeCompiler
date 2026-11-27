# MathCore runtime for Modula-2

This reference documents the MathCore runtime as exposed to the Modula-2 language core ('modula-2-bounded'). Its language-specific names, signatures, generated C mappings, and example are listed below. Runtime helpers are included only when referenced by the program.

MathCore emits static C11 wrappers for common mathematical operations. Its functions are available automatically to languages with a MathCore binding and are emitted when referenced. BASIC and classic Pascal language translators currently use the corresponding `rb_math_*` functions for their math expressions. Modula-2 also maps its `MathLib0` subset to MathCore. Direct C projects may call them when the Math core is selected. See [native-language examples](../../RuntimeCore/LanguageExamples.md#mathcore) for syntax in these frontends.

## Available functions

All arguments and results are `double`.

| C API | Meaning |
|---|---|
| `rb_math_abs(x)` | Absolute value |
| `rb_math_sin(x)`, `rb_math_cos(x)`, `rb_math_tan(x)` | Trigonometric functions; `x` is in radians |
| `rb_math_asin(x)`, `rb_math_acos(x)`, `rb_math_atan(x)`, `rb_math_atan2(y, x)` | Inverse trigonometric functions; results are in radians |
| `rb_math_sqrt(x)` | Square root |
| `rb_math_power(x, y)` | `x` raised to `y` |
| `rb_math_ln(x)`, `rb_math_log10(x)`, `rb_math_log2(x)` | Natural, base-10, and base-2 logarithms |
| `rb_math_exp(x)` | e raised to `x` |
| `rb_math_floor(x)`, `rb_math_ceil(x)`, `rb_math_round(x)`, `rb_math_trunc(x)` | Standard C floor, ceiling, nearest-integer, and truncation operations |
| `rb_math_sign(x)` | -1, 0, or 1 as a `double` |
| `rb_math_min(x, y)`, `rb_math_max(x, y)`, `rb_math_hypot(x, y)` | Minimum, maximum, and Euclidean hypotenuse |
| `rb_math_degrees(x)`, `rb_math_radians(x)` | Convert radians to degrees or degrees to radians |

## Example

```c
#include <stdio.h>

/* With MathCore selected, call its generated wrappers from your C source. */
int main(void) {
    double result = rb_math_power(rb_math_sqrt(81.0), 2.0);
    printf("%.0f\n", result);
    return 0;
}
```

The runtime fragment is composed before the source, so the generated functions are visible in the same translation unit. Domain errors follow the platform C math library behavior (for example, `sqrt` of a negative value can produce NaN). The build's C compiler and target math library determine floating-point edge behavior.
