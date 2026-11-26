namespace Fortran77Core.Syntax;

internal abstract record FortranNode(int Line, int Column);
internal sealed record FortranProgram(string Name, IReadOnlyList<FortranStatement> Statements) : FortranNode(1, 1);
internal abstract record FortranStatement(int Line, int Column) : FortranNode(Line, Column);
internal enum FortranType { Integer, Real, DoublePrecision }
internal sealed record FortranDeclaration(FortranType Type, IReadOnlyList<string> Names, int AtLine, int AtColumn) : FortranStatement(AtLine, AtColumn);
internal sealed record FortranAssignment(string Name, FortranExpression Value, int AtLine, int AtColumn) : FortranStatement(AtLine, AtColumn);
internal sealed record FortranPrint(IReadOnlyList<FortranExpression> Values, int AtLine, int AtColumn) : FortranStatement(AtLine, AtColumn);
internal sealed record FortranIf(FortranExpression Condition, IReadOnlyList<FortranStatement> Body, int AtLine, int AtColumn) : FortranStatement(AtLine, AtColumn);
internal abstract record FortranExpression(int Line, int Column) : FortranNode(Line, Column);
internal sealed record FortranNumber(string Value, int AtLine, int AtColumn) : FortranExpression(AtLine, AtColumn);
internal sealed record FortranVariable(string Name, int AtLine, int AtColumn) : FortranExpression(AtLine, AtColumn);
internal sealed record FortranUnary(string Operator, FortranExpression Operand, int AtLine, int AtColumn) : FortranExpression(AtLine, AtColumn);
internal sealed record FortranBinary(FortranExpression Left, string Operator, FortranExpression Right, int AtLine, int AtColumn) : FortranExpression(AtLine, AtColumn);
