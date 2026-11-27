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
