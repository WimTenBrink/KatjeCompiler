namespace Algol60Core.Lexing;

internal enum AlgolTokenKind
{
    Identifier, Number, Assign, Plus, Minus, Star, Slash, LeftParen, RightParen, Comma,
    Semicolon, Period, Equal, NotEqual, Less, LessEqual, Greater, GreaterEqual, End
}

internal sealed record AlgolToken(AlgolTokenKind Kind, string Text, int Line, int Column);

internal static class AlgolLexer
{
    public static IReadOnlyList<AlgolToken> Lex(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var tokens = new List<AlgolToken>();
        string[] lines = source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
        {
            string line = lines[lineIndex];
            int position = 0;
            while (position < line.Length)
            {
                char current = line[position];
                if (char.IsWhiteSpace(current)) { position++; continue; }
                if (current == '%') break;
                int start = position;
                if (char.IsAsciiLetter(current) || current == '_')
                {
                    position++;
                    while (position < line.Length && (char.IsAsciiLetterOrDigit(line[position]) || line[position] == '_')) position++;
                    tokens.Add(new(AlgolTokenKind.Identifier, line[start..position], lineIndex + 1, start + 1));
                    continue;
                }
                if (char.IsAsciiDigit(current) || (current == '.' && position + 1 < line.Length && char.IsAsciiDigit(line[position + 1])))
                {
                    position = ReadNumber(line, position, lineIndex + 1);
                    tokens.Add(new(AlgolTokenKind.Number, line[start..position], lineIndex + 1, start + 1));
                    continue;
                }
                AlgolTokenKind kind;
                switch (current)
                {
                    case ':':
                        position++;
                        if (position >= line.Length || line[position] != '=') Fail("Assignment operator must be ':='.", lineIndex + 1, start + 1);
                        position++; kind = AlgolTokenKind.Assign; break;
                    case '+': kind = AlgolTokenKind.Plus; position++; break;
                    case '-': kind = AlgolTokenKind.Minus; position++; break;
                    case '*': kind = AlgolTokenKind.Star; position++; break;
                    case '/': kind = AlgolTokenKind.Slash; position++; break;
                    case '(': kind = AlgolTokenKind.LeftParen; position++; break;
                    case ')': kind = AlgolTokenKind.RightParen; position++; break;
                    case ',': kind = AlgolTokenKind.Comma; position++; break;
                    case ';': kind = AlgolTokenKind.Semicolon; position++; break;
                    case '.': kind = AlgolTokenKind.Period; position++; break;
                    case '=': kind = AlgolTokenKind.Equal; position++; break;
                    case '<':
                        position++;
                        if (position < line.Length && line[position] == '=') { position++; kind = AlgolTokenKind.LessEqual; }
                        else if (position < line.Length && line[position] == '>') { position++; kind = AlgolTokenKind.NotEqual; }
                        else kind = AlgolTokenKind.Less;
                        break;
                    case '>':
                        position++;
                        if (position < line.Length && line[position] == '=') { position++; kind = AlgolTokenKind.GreaterEqual; }
                        else kind = AlgolTokenKind.Greater;
                        break;
                    case '!':
                        position++;
                        if (position >= line.Length || line[position] != '=') Fail("Use '!=' or '<>' for inequality.", lineIndex + 1, start + 1);
                        position++; kind = AlgolTokenKind.NotEqual; break;
                    default: Fail($"Unsupported character '{current}'.", lineIndex + 1, start + 1); return [];
                }
                tokens.Add(new(kind, line[start..position], lineIndex + 1, start + 1));
            }
        }
        tokens.Add(new(AlgolTokenKind.End, string.Empty, lines.Length, 1));
        return tokens;
    }

    private static int ReadNumber(string line, int position, int lineNumber)
    {
        int start = position;
        bool digits = false;
        while (position < line.Length && char.IsAsciiDigit(line[position])) { position++; digits = true; }
        if (position < line.Length && line[position] == '.')
        {
            position++;
            while (position < line.Length && char.IsAsciiDigit(line[position])) { position++; digits = true; }
        }
        if (!digits) Fail("Malformed numeric literal.", lineNumber, start + 1);
        if (position < line.Length && line[position] is 'e' or 'E')
        {
            position++;
            if (position < line.Length && line[position] is '+' or '-') position++;
            int exponentStart = position;
            while (position < line.Length && char.IsAsciiDigit(line[position])) position++;
            if (exponentStart == position) Fail("Numeric exponent requires at least one digit.", lineNumber, start + 1);
        }
        return position;
    }

    private static void Fail(string message, int line, int column) =>
        throw new LanguageSyntaxException(new LanguageDiagnostic(message, line, column));
}
