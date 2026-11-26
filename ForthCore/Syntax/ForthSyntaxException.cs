namespace ForthCore.Syntax;

public sealed class ForthSyntaxException(string message, int line, int column) : Exception($"{message} at line {line}, column {column}.") { public int Line { get; } = line; public int Column { get; } = column; }
