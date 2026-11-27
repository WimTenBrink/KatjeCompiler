# MathCore examples

## basic

```basic
PRINT SQR(81) + SIN(0.5)
```

## c

```c
#include <stdio.h>
int main(void) { printf("%.3f\n", rb_math_sqrt(81.0) + rb_math_sin(0.5)); return 0; }
```

## pascal

```pascal
program MathExample;
begin
  writeln(Sqrt(81) + Sin(0.5));
end.
```

## modula-2-bounded

```modula2
MODULE MathExample;
IMPORT InOut, MathLib0, RealInOut;
VAR Value: REAL;
BEGIN
  Value := MathLib0.Sqrt(81.0) + MathLib0.Sin(0.5);
  InOut.WriteString("result: ");
  RealInOut.WriteReal(Value);
  InOut.WriteLn;
END MathExample.
```
