namespace AwkCore.Lexing;

internal enum AwkTokenKind
{
    Identifier,
    Number,
    String,
    Record,
    Symbol,
    NewLine,
    End
}

internal readonly record struct AwkToken(AwkTokenKind Kind, string Text, int Line, int Column);
