namespace ForthCore.Lexing;

public enum ForthTokenKind { Number, Word, End }
public readonly record struct ForthToken(ForthTokenKind Kind, string Text, int Line, int Column);
public sealed class ForthLexException(string message, int line, int column) : Exception($"{message} at line {line}, column {column}.") { public int Line { get; } = line; public int Column { get; } = column; }

public static class Lexer
{
    public static IReadOnlyList<ForthToken> Tokenize(string source)
    {
        var result = new List<ForthToken>(); int line = 1, column = 1, i = 0;
        while (i < source.Length)
        {
            char c = source[i];
            if (c == '\r' || c == '\n') { i++; if (c == '\r' && i < source.Length && source[i] == '\n') i++; line++; column = 1; continue; }
            if (char.IsWhiteSpace(c)) { i++; column++; continue; }
            if (c == '\\') { while (i < source.Length && source[i] != '\r' && source[i] != '\n') i++; continue; }
            if (c == ')') throw new ForthLexException("Unexpected closing comment delimiter", line, column); if (c == '(') { int sl = line, sc = column; i++; column++; int depth = 1; while (i < source.Length && depth > 0) { if (source[i] == '(') { depth++; } else if (source[i] == ')') { depth--; } if (source[i] == '\r' || source[i] == '\n') { if (source[i] == '\r' && i + 1 < source.Length && source[i + 1] == '\n') i++; line++; column = 1; i++; continue; } i++; column++; } if (depth > 0) throw new ForthLexException("Unterminated comment", sl, sc); continue; }
            int startColumn = column, start = i;
            while (i < source.Length && !char.IsWhiteSpace(source[i]) && source[i] != '\\' && source[i] != '(' && source[i] != ')') { i++; column++; }
            string text = source[start..i];
            result.Add(long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out _) ? new(ForthTokenKind.Number, text, line, startColumn) : new(ForthTokenKind.Word, text.ToUpperInvariant(), line, startColumn));
        }
        result.Add(new(ForthTokenKind.End, string.Empty, line, column));
        return result;
    }
}
