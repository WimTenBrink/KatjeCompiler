namespace BCore.Syntax;

public sealed class BSyntaxException(string m, int l, int c) : Exception($"{m} at line {l}, column {c}. ") { public int Line { get; } = l; public int Column { get; } = c; }
