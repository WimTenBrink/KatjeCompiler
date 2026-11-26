namespace BCore.Syntax;

public sealed record BProgram(IReadOnlyList<FunctionDecl> Functions, IReadOnlyList<BStatement> MainStatements);
public sealed record FunctionDecl(string Name, IReadOnlyList<BStatement> Body, int Line, int Column);
public abstract record BStatement(int Line, int Column);
public sealed record DeclStatement(string Name, int Line, int Column) : BStatement(Line, Column);
public sealed record AssignStatement(string Name, BExpression Value, int Line, int Column) : BStatement(Line, Column);
public sealed record PrintStatement(BExpression Value, int Line, int Column) : BStatement(Line, Column);
public sealed record IfStatement(BExpression Condition, IReadOnlyList<BStatement> Body, int Line, int Column) : BStatement(Line, Column);
public sealed record WhileStatement(BExpression Condition, IReadOnlyList<BStatement> Body, int Line, int Column) : BStatement(Line, Column);
public sealed record BlockStatement(IReadOnlyList<BStatement> Body, int Line, int Column) : BStatement(Line, Column);
public sealed record ReturnStatement(BExpression? Value, int Line, int Column) : BStatement(Line, Column);
public abstract record BExpression(int Line, int Column);
public sealed record NumberExpression(long Value, int Line, int Column) : BExpression(Line, Column);
public sealed record NameExpression(string Name, int Line, int Column) : BExpression(Line, Column);
public sealed record UnaryExpression(string Op, BExpression Operand, int Line, int Column) : BExpression(Line, Column);
public sealed record BinaryExpression(string Op, BExpression Left, BExpression Right, int Line, int Column) : BExpression(Line, Column);
public sealed record CallExpression(string Name, int Line, int Column) : BExpression(Line, Column);
