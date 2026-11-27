namespace KatjeCompiler.Core.Lexing;

public enum TokenKind
{
    EndOfFile, NewLine, Identifier, Keyword, Number, String,
    Colon, Comma, Semicolon, LeftParen, RightParen, Hash,
    Plus, Minus, Star, Slash, Power, Equal, NotEqual, Less, Greater, LessEqual, GreaterEqual
}

public readonly record struct Token(TokenKind Kind, string Text, double NumberValue, int Line, int Column);

public sealed class BasicLexException(string message, int line, int column) : Exception($"{message} at line {line}, column {column}.")
{
    public int Line { get; } = line;
    public int Column { get; } = column;
}

public static class Lexer
{
    private static readonly HashSet<string> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "LET", "DIM", "PRINT", "IF", "THEN", "ELSE", "GOTO", "GOSUB", "RETURN", "FOR", "TO", "STEP", "NEXT",
        "WHILE", "WEND", "DATA", "READ", "RESTORE", "PAUSE", "END", "STOP", "CLS", "INK", "PAPER", "COLOR",
        "LOCATE", "AT", "SCREEN", "PALETTE", "PSET", "PLOT", "LINE", "DRAW", "BOX", "CIRCLE", "INPUT", "OPEN", "CLOSE",
        "LINEINPUT", "MOD", "AND", "OR", "NOT", "REM", "EOF", "TIMER", "INKEY$", "ABS", "INT", "SGN", "SQR", "SQRT",
        "SIN", "COS", "TAN", "ATN", "ASIN", "ACOS", "LOG", "LOG10", "LN", "EXP", "POWER", "POW", "FLOOR", "CEIL", "ROUND", "TRUNC", "RND", "UTF8VALID", "LEN", "LEFT$", "RIGHT$", "MID$", "CHR$", "ASC",
        "STR$", "VAL", "POINT"
    };

    public static IReadOnlyList<Token> Tokenize(ReadOnlySpan<char> source)
    {
        var scanner = new Scanner(source);
        return scanner.ScanTokens();
    }

    private ref struct Scanner(ReadOnlySpan<char> source)
    {
        private readonly ReadOnlySpan<char> _source = source;
        private readonly List<Token> _tokens = [];
        private int _start;
        private int _current;
        private int _line = 1;
        private int _column = 1;
        private int _startColumn = 1;

        public IReadOnlyList<Token> ScanTokens()
        {
            while (!AtEnd)
            {
                _start = _current;
                _startColumn = _column;
                ScanToken();
            }
            _tokens.Add(new Token(TokenKind.EndOfFile, string.Empty, 0, _line, _column));
            return _tokens;
        }

        private readonly bool AtEnd => _current >= _source.Length;
        private char Advance() { char value = _source[_current++]; _column++; return value; }
        private readonly char Peek() => AtEnd ? '\0' : _source[_current];
        private readonly char PeekNext() => _current + 1 >= _source.Length ? '\0' : _source[_current + 1];
        private bool Match(char expected) { if (AtEnd || _source[_current] != expected) return false; _current++; _column++; return true; }

        private void ScanToken()
        {
            char c = Advance();
            switch (c)
            {
                case ' ': case '\t': case '\f': return;
                case '\r':
                    if (Match('\n')) { }
                    Add(TokenKind.NewLine, "\\n");
                    _line++; _column = 1;
                    return;
                case '\n': Add(TokenKind.NewLine, "\\n"); _line++; _column = 1; return;
                case '\'': SkipComment(); return;
                case '"': ScanString(); return;
                case ':': Add(TokenKind.Colon, ":"); return;
                case ',': Add(TokenKind.Comma, ","); return;
                case ';': Add(TokenKind.Semicolon, ";"); return;
                case '(': Add(TokenKind.LeftParen, "("); return;
                case ')': Add(TokenKind.RightParen, ")"); return;
                case '#': Add(TokenKind.Hash, "#"); return;
                case '+': Add(TokenKind.Plus, "+"); return;
                case '-': Add(TokenKind.Minus, "-"); return;
                case '*': Add(TokenKind.Star, "*"); return;
                case '/': Add(TokenKind.Slash, "/"); return;
                case '^': Add(TokenKind.Power, "^"); return;
                case '=': Add(TokenKind.Equal, "="); return;
                case '<':
                    if (Match('=')) Add(TokenKind.LessEqual, "<=");
                    else if (Match('>')) Add(TokenKind.NotEqual, "<>");
                    else Add(TokenKind.Less, "<");
                    return;
                case '>': Add(Match('=') ? TokenKind.GreaterEqual : TokenKind.Greater, _source[_start.._current].ToString()); return;
                case '&': ScanRadixNumber(); return;
                default:
                    if (char.IsDigit(c)) { ScanNumber(); return; }
                    if (char.IsLetter(c) || c == '_') { ScanIdentifier(); return; }
                    throw new BasicLexException($"Unexpected character '{c}'", _line, _startColumn);
            }
        }

        private void ScanIdentifier()
        {
            while (char.IsLetterOrDigit(Peek()) || Peek() == '_') Advance();
            if (Peek() == '$') Advance();
            string text = _source[_start.._current].ToString();
            if (text.Equals("REM", StringComparison.OrdinalIgnoreCase)) { SkipComment(); return; }
            Add(Keywords.Contains(text) ? TokenKind.Keyword : TokenKind.Identifier, text.ToUpperInvariant());
        }

        private void ScanNumber()
        {
            while (char.IsDigit(Peek())) Advance();
            if (Peek() == '.' && char.IsDigit(PeekNext()))
            {
                Advance();
                while (char.IsDigit(Peek())) Advance();
            }
            if (Peek() is 'e' or 'E')
            {
                int exponentPosition = _current;
                Advance();
                if (Peek() is '+' or '-') Advance();
                if (!char.IsDigit(Peek())) { _current = exponentPosition; _column -= _current - exponentPosition; }
                else while (char.IsDigit(Peek())) Advance();
            }
            string text = _source[_start.._current].ToString();
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                throw new BasicLexException($"Invalid number '{text}'", _line, _startColumn);
            Add(TokenKind.Number, text, value);
        }

        private void ScanRadixNumber()
        {
            char prefix = Peek();
            if (prefix is not ('H' or 'h' or 'B' or 'b'))
                throw new BasicLexException("Expected H or B after '&'", _line, _startColumn);
            Advance();
            int digitsStart = _current;
            while (char.IsAsciiHexDigit(Peek())) Advance();
            if (digitsStart == _current) throw new BasicLexException("Expected digits after radix prefix", _line, _startColumn);
            string digits = _source[digitsStart.._current].ToString();
            bool binary = prefix is 'B' or 'b';
            if (binary && digits.Any(ch => ch is not ('0' or '1')))
                throw new BasicLexException("Binary literals may contain only 0 and 1", _line, _startColumn);
            double value = Convert.ToInt64(digits, binary ? 2 : 16);
            Add(TokenKind.Number, _source[_start.._current].ToString(), value);
        }

        private void ScanString()
        {
            var value = new StringBuilder();
            while (!AtEnd)
            {
                char c = Advance();
                if (c == '"')
                {
                    if (Peek() == '"') { Advance(); value.Append('"'); continue; }
                    Add(TokenKind.String, value.ToString());
                    return;
                }
                if (c is '\r' or '\n') throw new BasicLexException("Unterminated string literal", _line, _startColumn);
                value.Append(c);
            }
            throw new BasicLexException("Unterminated string literal", _line, _startColumn);
        }

        private void SkipComment()
        {
            while (!AtEnd && Peek() is not ('\r' or '\n')) Advance();
        }

        private void Add(TokenKind kind, string text, double number = 0) => _tokens.Add(new Token(kind, text, number, _line, _startColumn));
    }
}
