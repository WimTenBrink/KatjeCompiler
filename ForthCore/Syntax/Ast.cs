namespace ForthCore.Syntax;

public sealed record ForthProgram(IReadOnlyList<ForthItem> Items);
public abstract record ForthItem;
public sealed record ConstantItem(string Name, long Value, int Line, int Column) : ForthItem;
public sealed record WordItem(string Name, IReadOnlyList<ForthInstruction> Body, int Line, int Column) : ForthItem;
public abstract record ForthInstruction(int Line, int Column);
public sealed record PushInstruction(long Value, int Line, int Column) : ForthInstruction(Line, Column);
public sealed record OperationInstruction(string Name, int Line, int Column) : ForthInstruction(Line, Column);
public sealed record PrintInstruction(bool NewLine, int Line, int Column) : ForthInstruction(Line, Column);
public sealed record IfInstruction(IReadOnlyList<ForthInstruction> ThenPart, IReadOnlyList<ForthInstruction> ElsePart, int Line, int Column) : ForthInstruction(Line, Column);
public sealed record UntilInstruction(IReadOnlyList<ForthInstruction> Body, int Line, int Column) : ForthInstruction(Line, Column);
