namespace KatjeCompiler.Core.Syntax;

public sealed record BasicProgram(IReadOnlyList<BasicLine> Lines, IReadOnlyList<DataEntry> DataTable, bool UsesGraphics);

public sealed record BasicLine(int? Number, IReadOnlyList<BasicStatement> Statements, int SourceLine);

public sealed record DataEntry(BasicValue Value, int LineNumber, int SourceLine);

public readonly record struct BasicValue(double Number, string? Text = null)
{
    public bool IsString => Text is not null;
    public static BasicValue FromNumber(double value) => new(value);
    public static BasicValue FromString(string value) => new(0, value);
    public double AsNumber() => IsString ? double.TryParse(Text, CultureInfo.InvariantCulture, out double value) ? value : 0 : Number;
    public string AsString() => IsString ? Text! : Number.ToString("G", CultureInfo.InvariantCulture);
    public bool IsTrue => AsNumber() != 0;
}

public abstract record BasicStatement(int SourceLine);
public sealed record AssignmentStatement(string Name, IReadOnlyList<BasicExpression> Indices, BasicExpression Value, int SourceLine) : BasicStatement(SourceLine);
public sealed record DimStatement(string Name, IReadOnlyList<BasicExpression> Dimensions, int SourceLine) : BasicStatement(SourceLine);
public sealed record PrintStatement(IReadOnlyList<PrintItem> Items, bool NewLine, int SourceLine, int? Channel = null) : BasicStatement(SourceLine);
public sealed record PrintAtStatement(BasicExpression Row, BasicExpression Column, BasicExpression Value, int SourceLine) : BasicStatement(SourceLine);
public sealed record PrintItem(BasicExpression Expression, PrintSeparator SeparatorAfter);
public enum PrintSeparator { None, Semicolon, Comma }
public sealed record IfStatement(BasicExpression Condition, BasicStatement Then, BasicStatement? Else, int SourceLine) : BasicStatement(SourceLine);
public sealed record GotoStatement(int TargetLine, int SourceLine) : BasicStatement(SourceLine);
public sealed record GosubStatement(BasicExpression Target, int SourceLine) : BasicStatement(SourceLine)
{
    public int? TargetLine => Target is NumberExpression number && number.Value == Math.Truncate(number.Value) && number.Value is >= 1 and <= 65535
        ? (int)number.Value : null;
}
public sealed record ReturnStatement(int SourceLine) : BasicStatement(SourceLine);
public sealed record ForStatement(string Name, BasicExpression Start, BasicExpression End, BasicExpression Step, int SourceLine) : BasicStatement(SourceLine);
public sealed record NextStatement(string? Name, int SourceLine) : BasicStatement(SourceLine);
public sealed record WhileStatement(BasicExpression Condition, int SourceLine) : BasicStatement(SourceLine);
public sealed record WendStatement(int SourceLine) : BasicStatement(SourceLine);
public sealed record DataStatement(IReadOnlyList<BasicValue> Values, int SourceLine) : BasicStatement(SourceLine);
public sealed record ReadStatement(IReadOnlyList<string> Names, int SourceLine) : BasicStatement(SourceLine);
public sealed record RestoreStatement(int? TargetLine, int SourceLine) : BasicStatement(SourceLine);
public sealed record PauseStatement(BasicExpression Duration, int SourceLine) : BasicStatement(SourceLine);
public sealed record EndStatement(int SourceLine) : BasicStatement(SourceLine);
public sealed record ClsStatement(int SourceLine) : BasicStatement(SourceLine);
public sealed record InkStatement(BasicExpression Color, int SourceLine) : BasicStatement(SourceLine);
public sealed record PaperStatement(BasicExpression Color, int SourceLine) : BasicStatement(SourceLine);
public sealed record ColorStatement(BasicExpression Foreground, BasicExpression? Background, int SourceLine) : BasicStatement(SourceLine);
public sealed record LocateStatement(BasicExpression Row, BasicExpression Column, int SourceLine) : BasicStatement(SourceLine);
public sealed record ScreenStatement(BasicExpression Mode, int SourceLine) : BasicStatement(SourceLine);
public sealed record PaletteStatement(BasicExpression Index, BasicExpression Red, BasicExpression Green, BasicExpression Blue, int SourceLine) : BasicStatement(SourceLine);
public sealed record PsetStatement(BasicExpression X, BasicExpression Y, BasicExpression? Color, int SourceLine) : BasicStatement(SourceLine);
public sealed record LineStatement(BasicExpression X1, BasicExpression Y1, BasicExpression X2, BasicExpression Y2, BasicExpression? Color, int SourceLine) : BasicStatement(SourceLine);
public sealed record DrawStatement(BasicExpression Dx, BasicExpression Dy, int SourceLine) : BasicStatement(SourceLine);
public sealed record BoxStatement(BasicExpression X1, BasicExpression Y1, BasicExpression X2, BasicExpression Y2, BasicExpression? Color, BasicExpression? Fill, int SourceLine) : BasicStatement(SourceLine);
public sealed record CircleStatement(BasicExpression X, BasicExpression Y, BasicExpression Radius, BasicExpression? Color, BasicExpression? Fill, int SourceLine) : BasicStatement(SourceLine);
public sealed record InputStatement(string? Prompt, IReadOnlyList<string> Names, int SourceLine, int? Channel = null, bool LineInput = false) : BasicStatement(SourceLine);
public sealed record OpenStatement(BasicExpression Channel, BasicExpression FileName, BasicExpression Mode, int SourceLine) : BasicStatement(SourceLine);
public sealed record CloseStatement(BasicExpression Channel, int SourceLine) : BasicStatement(SourceLine);

public abstract record BasicExpression;
public sealed record NumberExpression(double Value) : BasicExpression;
public sealed record StringExpression(string Value) : BasicExpression;
public sealed record VariableExpression(string Name) : BasicExpression;
public sealed record ArrayExpression(string Name, IReadOnlyList<BasicExpression> Indices) : BasicExpression;
public sealed record StringSliceExpression(string Name, BasicExpression Start, BasicExpression End) : BasicExpression;
public sealed record UnaryExpression(string Operator, BasicExpression Operand) : BasicExpression;
public sealed record BinaryExpression(BasicExpression Left, string Operator, BasicExpression Right) : BasicExpression;
public sealed record CallExpression(string Name, IReadOnlyList<BasicExpression> Arguments) : BasicExpression;
