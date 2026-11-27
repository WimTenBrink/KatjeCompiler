namespace AwkCore.Syntax;

internal sealed record AwkProgram(IReadOnlyList<AwkStatement> Begin, IReadOnlyList<AwkRule> Rules, IReadOnlyList<AwkStatement> End);
internal sealed record AwkRule(AwkExpression? Pattern, IReadOnlyList<AwkStatement> Statements);

internal abstract record AwkStatement;
internal sealed record AwkPrint(IReadOnlyList<AwkExpression> Values) : AwkStatement;
internal sealed record AwkAssignment(string Name, AwkExpression Value) : AwkStatement;
internal sealed record AwkIf(AwkExpression Condition, AwkStatement Then, AwkStatement? Else) : AwkStatement;
internal sealed record AwkNext : AwkStatement;
internal sealed record AwkBlock(IReadOnlyList<AwkStatement> Statements) : AwkStatement;

internal abstract record AwkExpression;
internal sealed record AwkNumber(string Value) : AwkExpression;
internal sealed record AwkString(string Value) : AwkExpression;
internal sealed record AwkVariable(string Name) : AwkExpression;
internal sealed record AwkRecord : AwkExpression;
internal sealed record AwkCall(string Name, IReadOnlyList<AwkExpression> Arguments) : AwkExpression;
internal sealed record AwkUnary(string Operator, AwkExpression Operand) : AwkExpression;
internal sealed record AwkBinary(AwkExpression Left, string Operator, AwkExpression Right) : AwkExpression;
