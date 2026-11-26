namespace LispCore.Lexing;

public enum LispTokenKind
{
    OpenParenthesis,
    CloseParenthesis,
    Atom,
    End
}

public readonly record struct LispToken(LispTokenKind Kind, string Text, int Line, int Column);

public static class LispLexer
{
    public static IReadOnlyList<LispToken> Lex(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var tokens = new List<LispToken>();
        int line = 1;
        int column = 1;

        for (int i = 0; i < source.Length;)
        {
            char current = source[i];
            if (current is '\r' or '\n')
            {
                if (current == '\r' && i + 1 < source.Length && source[i + 1] == '\n') i++;
                i++;
                line++;
                column = 1;
                continue;
            }

            if (char.IsWhiteSpace(current))
            {
                i++;
                column++;
                continue;
            }

            if (current == ';')
            {
                while (i < source.Length && source[i] is not '\r' and not '\n')
                {
                    i++;
                    column++;
                }
                continue;
            }

            if (current is '(' or ')')
            {
                LispTokenKind kind = current == '(' ? LispTokenKind.OpenParenthesis : LispTokenKind.CloseParenthesis;
                tokens.Add(new LispToken(kind, current.ToString(), line, column));
                i++;
                column++;
                continue;
            }

            int start = i;
            int startColumn = column;
            while (i < source.Length && !char.IsWhiteSpace(source[i]) && source[i] is not '(' and not ')' and not ';')
            {
                i++;
                column++;
            }
            tokens.Add(new LispToken(LispTokenKind.Atom, source[start..i], line, startColumn));
        }

        tokens.Add(new LispToken(LispTokenKind.End, string.Empty, line, column));
        return tokens;
    }
}
