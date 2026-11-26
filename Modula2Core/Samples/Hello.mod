MODULE Hello;
IMPORT InOut, RealInOut, MathLib0;

CONST Limit = 3;
TYPE
  Small = 0..20;
  Vector = ARRAY [0..2] OF INTEGER;
  Pair = RECORD
    Left, Right: INTEGER;
  END;
  Shade = (Red, Green, Blue);
VAR
  Index: INTEGER;
  Input: INTEGER;
  Score: Small;
  Result: REAL;
  Item: Pair;
  Values: Vector;
  Color: Shade;

PROCEDURE Report;
BEGIN
  InOut.WriteString("Sum: ");
  InOut.WriteInt(Score, 0);
  InOut.WriteLn;
END Report;

BEGIN
  InOut.WriteString("Enter an integer: ");
  InOut.ReadInt(Input);
  InOut.WriteString("You entered: ");
  InOut.WriteInt(Input, 0);
  InOut.WriteLn;
  Score := 0;
  Values[0] := 3;
  Values[1] := 4;
  Values[2] := 5;
  Item.Left := Values[0];
  Item.Right := Values[1];
  Score := Score + Values[2];
  Color := Green;
  FOR Index := 1 TO Limit DO
    Score := Score + Index;
  END;
  IF Score > 0 THEN
    Report;
  ELSIF Score = 0 THEN
    InOut.WriteString("Zero");
    InOut.WriteLn;
  ELSE
    InOut.WriteString("Negative");
    InOut.WriteLn;
  END;
  CASE Color OF
    Red: InOut.WriteString("red");
  | Green: InOut.WriteString("green");
  | Blue: InOut.WriteString("blue");
  ELSE InOut.WriteString("unknown");
  END;
  InOut.WriteLn;
  Result := MathLib0.Sqrt(Item.Left * Item.Left + Item.Right * Item.Right);
  InOut.WriteString("Result: ");
  RealInOut.WriteReal(Result, 2);
  RealInOut.WriteLn;
END Hello.
