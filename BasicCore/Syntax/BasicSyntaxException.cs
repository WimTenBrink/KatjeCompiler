namespace KatjeCompiler.Core.Syntax;

public sealed class BasicSyntaxException(string message, int line, int column) : Exception($"{message} at source line {line}, column {column}.")
{
    public int Line { get; } = line;
    public int Column { get; } = column;
}
