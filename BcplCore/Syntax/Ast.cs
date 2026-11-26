namespace BcplCore.Syntax;

public sealed record BcplProgram(IReadOnlyList<BcplStatement> Statements);
public abstract record BcplStatement(int Line, int Column);
public sealed record LetStatement(string Name, BcplExpression Value, int Line, int Column) : BcplStatement(Line, Column);
public sealed record AssignStatement(string Name, BcplExpression Value, int Line, int Column) : BcplStatement(Line, Column);
public sealed record PrintStatement(BcplExpression Value, int Line, int Column) : BcplStatement(Line, Column);
public sealed record IfStatement(BcplExpression Condition, BcplStatement Body, int Line, int Column) : BcplStatement(Line, Column);
public sealed record WhileStatement(BcplExpression Condition, BcplStatement Body, int Line, int Column) : BcplStatement(Line, Column);
public sealed record BeginStatement(IReadOnlyList<BcplStatement> Body, int Line, int Column) : BcplStatement(Line, Column);
public abstract record BcplExpression(int Line, int Column);
public sealed record BcplNumber(long Value, int Line, int Column) : BcplExpression(Line, Column);
public sealed record BcplName(string Name, int Line, int Column) : BcplExpression(Line, Column);
public sealed record BcplUnary(string Op, BcplExpression Operand, int Line, int Column) : BcplExpression(Line, Column);
public sealed record BcplBinary(string Op, BcplExpression Left, BcplExpression Right, int Line, int Column) : BcplExpression(Line, Column);
