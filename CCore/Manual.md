# C11 language reference

C projects use C11 source directly. KatjeCompiler saves your `.c` file and sends it to the configured Clang compiler. Compilation diagnostics from Clang are shown in Build Output. The C runtime math library is available through `<math.h>`; link with the platform math library when required (Linux Clang builds add `-lm`).

## Program structure

```c
#include <stdio.h>
#include <math.h>

int main(void) {
    double x = 0.5;
    printf("sin=%g power=%g\\n", sin(x), pow(x, 2.0));
    return 0;
}
```

## Comments

- `// comment` comments through the end of the line.
- `/* comment */` comments a region, including multiple lines.

## Standard library math

Include `<math.h>`. Common functions are `sin`, `cos`, `tan`, `asin`, `acos`, `atan`, `atan2`, `pow`, `sqrt`, `log` (natural logarithm), `log10`, `exp`, `fabs`, `ceil`, `floor`, `round`, `trunc`, and `fmod`. Trigonometric functions use radians. Use `M_PI` where supported or define a project constant for pi.

## Supported language

The editor accepts C11 source; KatjeCompiler does not restrict C statements. The configured compiler is the authority for language and platform diagnostics. Standard input/output functions such as `printf`, `scanf`, `puts`, and `fgets` are available through `<stdio.h>`.
