namespace LispCore.Parsing;

public static class LispParser
{
    public static IReadOnlyList<LispForm> Parse(IReadOnlyList<LispToken> tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        var parser = new Parser(tokens);
        return parser.ParseProgram();
    }

    private sealed class Parser(IReadOnlyList<LispToken> tokens)
    {
        private int _position;

        public IReadOnlyList<LispForm> ParseProgram()
        {
            var forms = new List<LispForm>();
            while (Current.Kind != LispTokenKind.End)
            {
                if (Current.Kind == LispTokenKind.CloseParenthesis)
                    throw Error("Unexpected closing parenthesis", Current);
                forms.Add(ParseForm());
            }
            return forms;
        }

        private LispForm ParseForm()
        {
            LispToken token = Current;
            if (token.Kind == LispTokenKind.OpenParenthesis)
            {
                _position++;
                var items = new List<LispForm>();
                while (Current.Kind != LispTokenKind.CloseParenthesis)
                {
                    if (Current.Kind == LispTokenKind.End)
                        throw Error("Unclosed list", token);
                    items.Add(ParseForm());
                }
                _position++;
                return new LispList(items, token.Line, token.Column);
            }

            if (token.Kind != LispTokenKind.Atom)
                throw Error("Expected a Lisp form", token);

            _position++;
            if (long.TryParse(token.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long value))
                return new LispInteger(value, token.Line, token.Column);
            return new LispSymbol(token.Text.ToUpperInvariant(), token.Line, token.Column);
        }

        private LispToken Current => tokens[Math.Min(_position, tokens.Count - 1)];

        private static LispSyntaxException Error(string message, LispToken token) => new(message, token.Line, token.Column);
    }
}
