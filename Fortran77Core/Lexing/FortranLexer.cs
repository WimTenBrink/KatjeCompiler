namespace Fortran77Core.Lexing;

internal enum FortranTokenKind
{
    Identifier, Number, Plus, Minus, Star, Slash, LeftParen, RightParen, Comma,
    Equal, NotEqual, Less, LessEqual, Greater, GreaterEqual, EndOfLine
}

internal sealed record FortranToken(FortranTokenKind Kind, string Text, int Line, int Column);

internal static class FortranLexer
{
    public static IReadOnlyList<IReadOnlyList<FortranToken>> Lex(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var result = new List<IReadOnlyList<FortranToken>>();
        string[] sourceLines = source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        for (int lineIndex = 0; lineIndex < sourceLines.Length; lineIndex++)
        {
            string line = sourceLines[lineIndex];
            int lineNumber = lineIndex + 1;
            var tokens = new List<FortranToken>();
            if (line.Length > 0 && line[0] is 'C' or 'c' or '*')
            {
                result.Add(tokens);
                continue;
            }

            string padded = line.PadRight(6);
            for (int field = 0; field < 5; field++)
            {
                if (!char.IsAsciiDigit(padded[field]) && padded[field] != ' ')
                    Fail("Fixed-form columns 1-5 must contain only a statement number or spaces.", lineNumber, field + 1);
            }
            if (padded[5] is not (' ' or '0'))
                Fail("Continuation lines are outside this dialect; column 6 must be blank or zero.", lineNumber, 6);

            int codeLength = Math.Min(line.Length, 72);
            for (int i = 72; i < line.Length; i++)
            {
                if (!char.IsWhiteSpace(line[i]))
                    Fail("Text beyond fixed-form column 72 is not supported.", lineNumber, i + 1);
            }
            int position = Math.Min(6, codeLength);
            while (position < codeLength)
            {
                char current = line[position];
                if (char.IsWhiteSpace(current)) { position++; continue; }
                if (current == '!') break;
                int start = position;
                if (char.IsAsciiLetter(current) || current == '_')
                {
                    position++;
                    while (position < codeLength && (char.IsAsciiLetterOrDigit(line[position]) || line[position] == '_')) position++;
                    tokens.Add(new(FortranTokenKind.Identifier, line[start..position], lineNumber, start + 1));
                    continue;
                }
                if (char.IsAsciiDigit(current) || (current == '.' && position + 1 < codeLength && char.IsAsciiDigit(line[position + 1])))
                {
                    position = ReadNumber(line, position, codeLength, lineNumber);
                    tokens.Add(new(FortranTokenKind.Number, line[start..position], lineNumber, start + 1));
                    continue;
                }
                if (current == '.' && TryDottedRelation(line, ref position, codeLength, out FortranTokenKind relation))
                {
                    tokens.Add(new(relation, line[start..position], lineNumber, start + 1));
                    continue;
                }
                FortranTokenKind kind;
                switch (current)
                {
                    case '+': kind = FortranTokenKind.Plus; position++; break;
                    case '-': kind = FortranTokenKind.Minus; position++; break;
                    case '*': kind = FortranTokenKind.Star; position++; break;
                    case '/':
                        position++;
                        if (position < codeLength && line[position] == '=') { position++; kind = FortranTokenKind.NotEqual; }
                        else kind = FortranTokenKind.Slash;
                        break;
                    case '=': kind = FortranTokenKind.Equal; position++; break;
                    case '<':
                        position++;
                        if (position < codeLength && line[position] == '=') { position++; kind = FortranTokenKind.LessEqual; }
                        else kind = FortranTokenKind.Less;
                        break;
                    case '>':
                        position++;
                        if (position < codeLength && line[position] == '=') { position++; kind = FortranTokenKind.GreaterEqual; }
                        else kind = FortranTokenKind.Greater;
                        break;
                    case '(': kind = FortranTokenKind.LeftParen; position++; break;
                    case ')': kind = FortranTokenKind.RightParen; position++; break;
                    case ',': kind = FortranTokenKind.Comma; position++; break;
                    default: Fail($"Unsupported character '{current}' in fixed-form source.", lineNumber, position + 1); return [];
                }
                tokens.Add(new(kind, line[start..position], lineNumber, start + 1));
            }
            tokens.Add(new(FortranTokenKind.EndOfLine, string.Empty, lineNumber, line.Length + 1));
            result.Add(tokens);
        }
        return result;
    }

    private static int ReadNumber(string line, int position, int end, int lineNumber)
    {
        int start = position;
        bool digits = false;
        while (position < end && char.IsAsciiDigit(line[position])) { digits = true; position++; }
        if (position < end && line[position] == '.')
        {
            position++;
            while (position < end && char.IsAsciiDigit(line[position])) { digits = true; position++; }
        }
        if (!digits) Fail("Malformed numeric literal.", lineNumber, start + 1);
        if (position < end && line[position] is 'e' or 'E' or 'd' or 'D')
        {
            position++;
            if (position < end && line[position] is '+' or '-') position++;
            int exponentStart = position;
            while (position < end && char.IsAsciiDigit(line[position])) position++;
            if (exponentStart == position) Fail("Numeric exponent requires at least one digit.", lineNumber, start + 1);
        }
        return position;
    }

    private static bool TryDottedRelation(string line, ref int position, int end, out FortranTokenKind kind)
    {
        kind = default;
        int close = line.IndexOf('.', position + 1, end - position - 1);
        if (close < 0) return false;
        string op = line[(position + 1)..close].ToUpperInvariant();
        kind = op switch
        {
            "EQ" => FortranTokenKind.Equal, "NE" => FortranTokenKind.NotEqual,
            "LT" => FortranTokenKind.Less, "LE" => FortranTokenKind.LessEqual,
            "GT" => FortranTokenKind.Greater, "GE" => FortranTokenKind.GreaterEqual,
            _ => default
        };
        if (op is not ("EQ" or "NE" or "LT" or "LE" or "GT" or "GE")) return false;
        position = close + 1;
        return true;
    }

    private static void Fail(string message, int line, int column) =>
        throw new LanguageSyntaxException(new LanguageDiagnostic(message, line, column));
}
