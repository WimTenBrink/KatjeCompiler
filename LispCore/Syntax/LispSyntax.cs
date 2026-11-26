namespace LispCore.Syntax;

public abstract record LispForm(int Line, int Column);
public sealed record LispInteger(long Value, int Line, int Column) : LispForm(Line, Column);
public sealed record LispSymbol(string Name, int Line, int Column) : LispForm(Line, Column);
public sealed record LispList(IReadOnlyList<LispForm> Items, int Line, int Column) : LispForm(Line, Column);

public sealed class LispSyntaxException(string message, int line, int column)
    : Exception($"{message} at line {line}, column {column}.")
{
    public int Line { get; } = line;
    public int Column { get; } = column;
}
