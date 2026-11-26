namespace AwkCore.Lexing;

internal sealed class AwkLexer(string source)
{
    private int _position;
    private int _line = 1;
    private int _column = 1;

    public IReadOnlyList<AwkToken> Lex()
    {
        List<AwkToken> tokens = [];
        while (_position < source.Length)
        {
            char current = source[_position];
            if (current is ' ' or '\t' or '\r')
            {
                Advance();
                continue;
            }
            if (current == '\n')
            {
                tokens.Add(new(AwkTokenKind.NewLine, "\\n", _line, _column));
                Advance();
                continue;
            }
            if (current == '#')
            {
                while (_position < source.Length && source[_position] != '\n') Advance();
                continue;
            }
            if (char.IsLetter(current) || current == '_')
            {
                tokens.Add(ReadIdentifier());
                continue;
            }
            if (char.IsDigit(current) || current == '.' && Peek(1) is >= '0' and <= '9')
            {
                tokens.Add(ReadNumber());
                continue;
            }
            if (current == '"')
            {
                tokens.Add(ReadString());
                continue;
            }
            if (current == '$')
            {
                int line = _line, column = _column;
                Advance();
                if (_position >= source.Length || source[_position] != '0')
                    throw Error(line, column, "Only $0 (the current input record) is supported.");
                Advance();
                tokens.Add(new(AwkTokenKind.Record, "$0", line, column));
                continue;
            }

            int tokenLine = _line, tokenColumn = _column;
            string pair = _position + 1 < source.Length ? source.Substring(_position, 2) : string.Empty;
            if (pair is "==" or "!=" or "<=" or ">=" or "&&" or "||")
            {
                tokens.Add(new(AwkTokenKind.Symbol, pair, tokenLine, tokenColumn));
                Advance();
                Advance();
            }
            else if ("{}(),;+-*/!<>=".Contains(current))
            {
                tokens.Add(new(AwkTokenKind.Symbol, current.ToString(), tokenLine, tokenColumn));
                Advance();
            }
            else
            {
                throw Error(tokenLine, tokenColumn, $"Unexpected character '{current}'.");
            }
        }
        tokens.Add(new(AwkTokenKind.End, string.Empty, _line, _column));
        return tokens;
    }

    private AwkToken ReadIdentifier()
    {
        int start = _position, line = _line, column = _column;
        while (_position < source.Length && (char.IsLetterOrDigit(source[_position]) || source[_position] == '_')) Advance();
        return new(AwkTokenKind.Identifier, source[start.._position], line, column);
    }

    private AwkToken ReadNumber()
    {
        int start = _position, line = _line, column = _column;
        bool exponent = false;
        while (_position < source.Length)
        {
            char value = source[_position];
            if (char.IsDigit(value) || value == '.') Advance();
            else if ((value == 'e' || value == 'E') && !exponent)
            {
                exponent = true;
                Advance();
                if (_position < source.Length && source[_position] is '+' or '-') Advance();
            }
            else break;
        }
        string number = source[start.._position];
        if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            throw Error(line, column, $"Invalid number '{number}'.");
        return new(AwkTokenKind.Number, number, line, column);
    }

    private AwkToken ReadString()
    {
        int line = _line, column = _column;
        Advance();
        StringBuilder value = new();
        while (_position < source.Length && source[_position] != '"')
        {
            if (source[_position] == '\n') throw Error(line, column, "String literals cannot span lines.");
            if (source[_position] == '\\' && _position + 1 < source.Length)
            {
                Advance();
                char escaped = source[_position];
                value.Append(escaped switch { 'n' => '\n', 'r' => '\r', 't' => '\t', _ => escaped });
                Advance();
            }
            else
            {
                value.Append(source[_position]);
                Advance();
            }
        }
        if (_position >= source.Length) throw Error(line, column, "Unterminated string literal.");
        Advance();
        return new(AwkTokenKind.String, value.ToString(), line, column);
    }

    private char Peek(int offset) => _position + offset < source.Length ? source[_position + offset] : '\0';

    private void Advance()
    {
        if (source[_position++] == '\n')
        {
            _line++;
            _column = 1;
        }
        else _column++;
    }

    private static FormatException Error(int line, int column, string message) => new($"Line {line}, column {column}: {message}");
}
