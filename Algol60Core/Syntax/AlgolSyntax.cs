namespace Algol60Core.Syntax;

internal abstract record AlgolNode(int Line, int Column);
internal sealed record AlgolProgram(IReadOnlyList<AlgolDeclaration> Declarations, IReadOnlyList<AlgolStatement> Statements) : AlgolNode(1, 1);
internal enum AlgolType { Integer, Real }
internal sealed record AlgolDeclaration(AlgolType Type, IReadOnlyList<string> Names, int AtLine, int AtColumn) : AlgolNode(AtLine, AtColumn);
internal abstract record AlgolStatement(int Line, int Column) : AlgolNode(Line, Column);
internal sealed record AlgolAssignment(string Name, AlgolExpression Value, int AtLine, int AtColumn) : AlgolStatement(AtLine, AtColumn);
internal sealed record AlgolPrint(AlgolExpression Value, int AtLine, int AtColumn) : AlgolStatement(AtLine, AtColumn);
internal sealed record AlgolIf(AlgolExpression Condition, AlgolStatement Then, AlgolStatement? Else, int AtLine, int AtColumn) : AlgolStatement(AtLine, AtColumn);
internal sealed record AlgolBlock(IReadOnlyList<AlgolStatement> Statements, int AtLine, int AtColumn) : AlgolStatement(AtLine, AtColumn);
internal abstract record AlgolExpression(int Line, int Column) : AlgolNode(Line, Column);
internal sealed record AlgolNumber(string Value, int AtLine, int AtColumn) : AlgolExpression(AtLine, AtColumn);
internal sealed record AlgolVariable(string Name, int AtLine, int AtColumn) : AlgolExpression(AtLine, AtColumn);
internal sealed record AlgolUnary(string Operator, AlgolExpression Operand, int AtLine, int AtColumn) : AlgolExpression(AtLine, AtColumn);
internal sealed record AlgolBinary(AlgolExpression Left, string Operator, AlgolExpression Right, int AtLine, int AtColumn) : AlgolExpression(AtLine, AtColumn);
