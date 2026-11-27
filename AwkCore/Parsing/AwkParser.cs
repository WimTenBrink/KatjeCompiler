namespace AwkCore.Parsing;

internal sealed class AwkParser(IReadOnlyList<AwkToken> tokens)
{
    private int _position;

    public AwkProgram Parse()
    {
        List<AwkStatement> begin = [];
        List<AwkStatement> end = [];
        List<AwkRule> rules = [];
        SkipSeparators();
        while (Current.Kind != AwkTokenKind.End)
        {
            if (Current.Kind == AwkTokenKind.Identifier && Current.Text == "BEGIN")
            {
                Advance();
                begin.AddRange(ParseBlock().Statements);
            }
            else if (Current.Kind == AwkTokenKind.Identifier && Current.Text == "END")
            {
                Advance();
                end.AddRange(ParseBlock().Statements);
            }
            else if (Match("{"))
            {
                rules.Add(new(null, ParseBlockAfterOpen().Statements));
            }
            else
            {
                AwkExpression pattern = ParseExpression();
                Expect("{");
                rules.Add(new(pattern, ParseBlockAfterOpen().Statements));
            }
            SkipSeparators();
        }
        return new(begin, rules, end);
    }

    private AwkBlock ParseBlock()
    {
        Expect("{");
        return ParseBlockAfterOpen();
    }

    private AwkBlock ParseBlockAfterOpen()
    {
        List<AwkStatement> statements = [];
        SkipSeparators();
        while (!Check("}") && Current.Kind != AwkTokenKind.End)
        {
            statements.Add(ParseStatement());
            if (!Check("}") && Current.Kind is not (AwkTokenKind.NewLine or AwkTokenKind.End) && !Check(";"))
                throw Error(Current, "Expected a line break or ';' between statements.");
            SkipSeparators();
        }
        Expect("}");
        return new(statements);
    }

    private AwkStatement ParseStatement()
    {
        if (Match("{")) return ParseBlockAfterOpen();
        if (Current.Kind == AwkTokenKind.Identifier && Current.Text == "print")
        {
            Advance();
            List<AwkExpression> values = [];
            if (Current.Kind is not (AwkTokenKind.NewLine or AwkTokenKind.End) && !Check("}") && !Check(";"))
            {
                values.Add(ParseExpression());
                while (Match(",")) values.Add(ParseExpression());
            }
            return new AwkPrint(values);
        }
        if (Current.Kind == AwkTokenKind.Identifier && Current.Text == "if")
        {
            Advance();
            Expect("(");
            AwkExpression condition = ParseExpression();
            Expect(")");
            AwkStatement then = ParseStatement();
            int afterThen = _position;
            SkipSeparators();
            AwkStatement? otherwise = Current.Kind == AwkTokenKind.Identifier && Current.Text == "else" ? ParseElse() : null;
            if (otherwise is null) _position = afterThen;
            return new AwkIf(condition, then, otherwise);
        }
        if (Current.Kind == AwkTokenKind.Identifier && Current.Text == "next")
        {
            Advance();
            return new AwkNext();
        }
        if (Current.Kind == AwkTokenKind.Identifier && Peek(1).Text == "=")
        {
            string name = Advance().Text;
            Advance();
            return new AwkAssignment(name, ParseExpression());
        }
        throw Error(Current, "Expected print, an assignment, if, next, or a block.");
    }

    private AwkStatement ParseElse()
    {
        Advance();
        return ParseStatement();
    }

    private AwkExpression ParseExpression(int minimumPrecedence = 0)
    {
        AwkExpression left = ParseUnary();
        while (GetPrecedence(Current.Text) is int precedence && precedence >= minimumPrecedence)
        {
            string op = Advance().Text;
            AwkExpression right = ParseExpression(precedence + 1);
            left = new AwkBinary(left, op, right);
        }
        return left;
    }

    private AwkExpression ParseUnary()
    {
        if (Current.Text is "!" or "-")
        {
            string op = Advance().Text;
            return new AwkUnary(op, ParseUnary());
        }
        if (Match("("))
        {
            AwkExpression expression = ParseExpression();
            Expect(")");
            return expression;
        }
        AwkToken token = Advance();
        if (token.Kind == AwkTokenKind.Identifier && Match("("))
        {
            List<AwkExpression> arguments = [];
            if (!Check(")"))
            {
                arguments.Add(ParseExpression());
                while (Match(",")) arguments.Add(ParseExpression());
            }
            Expect(")");
            return new AwkCall(token.Text, arguments);
        }
        return token.Kind switch
        {
            AwkTokenKind.Number => new AwkNumber(token.Text),
            AwkTokenKind.String => new AwkString(token.Text),
            AwkTokenKind.Identifier => token.Text switch
            {
                "BEGIN" or "END" or "print" or "if" or "else" or "next" => throw Error(token, $"'{token.Text}' cannot be used as an expression."),
                _ => new AwkVariable(token.Text)
            },
            AwkTokenKind.Record => new AwkRecord(),
            _ => throw Error(token, "Expected a number, string, variable, function call, $0, or parenthesized expression.")
        };
    }

    private static int GetPrecedence(string op) => op switch
    {
        "||" => 1,
        "&&" => 2,
        "==" or "!=" or "<" or ">" or "<=" or ">=" => 3,
        "+" or "-" => 4,
        "*" or "/" => 5,
        _ => -1
    };

    private bool Match(string text)
    {
        if (!Check(text)) return false;
        Advance();
        return true;
    }

    private bool Check(string text) => Current.Text == text;

    private void Expect(string text)
    {
        if (!Match(text)) throw Error(Current, $"Expected '{text}'.");
    }

    private AwkToken Advance()
    {
        AwkToken token = Current;
        if (token.Kind != AwkTokenKind.End) _position++;
        return token;
    }

    private AwkToken Peek(int offset) => tokens[Math.Min(_position + offset, tokens.Count - 1)];
    private AwkToken Current => tokens[Math.Min(_position, tokens.Count - 1)];

    private void SkipSeparators()
    {
        while (Current.Kind == AwkTokenKind.NewLine || Check(";")) Advance();
    }

    private static FormatException Error(AwkToken token, string message) => new($"Line {token.Line}, column {token.Column}: {message}");
}
