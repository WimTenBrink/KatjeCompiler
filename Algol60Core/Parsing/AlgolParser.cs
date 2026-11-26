namespace Algol60Core.Parsing;

internal static class AlgolParser
{
    public static AlgolProgram Parse(IReadOnlyList<AlgolToken> tokens)
    {
        var parser = new Parser(tokens);
        AlgolProgram program = parser.ParseProgram();
        Validate(program);
        return program;
    }

    private static void Validate(AlgolProgram program)
    {
        var symbols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (AlgolDeclaration declaration in program.Declarations)
        {
            foreach (string name in declaration.Names)
                if (!symbols.Add(name)) Fail($"'{name}' is declared more than once.", declaration.Line, declaration.Column);
        }
        foreach (AlgolStatement statement in program.Statements) ValidateStatement(statement, symbols);
    }

    private static void ValidateStatement(AlgolStatement statement, IReadOnlySet<string> symbols)
    {
        switch (statement)
        {
            case AlgolAssignment assignment:
                RequireDeclared(assignment.Name, assignment.Line, assignment.Column, symbols);
                ValidateExpression(assignment.Value, symbols);
                break;
            case AlgolPrint print:
                ValidateExpression(print.Value, symbols);
                break;
            case AlgolIf conditional:
                if (conditional.Condition is not AlgolBinary condition || !IsRelation(condition.Operator))
                    throw new LanguageSyntaxException(new LanguageDiagnostic("IF requires a single relational comparison.", conditional.Line, conditional.Column));
                ValidateExpression(condition.Left, symbols);
                ValidateExpression(condition.Right, symbols);
                ValidateStatement(conditional.Then, symbols);
                if (conditional.Else is not null) ValidateStatement(conditional.Else, symbols);
                break;
            case AlgolBlock block:
                foreach (AlgolStatement child in block.Statements) ValidateStatement(child, symbols);
                break;
        }
    }

    private static void ValidateExpression(AlgolExpression expression, IReadOnlySet<string> symbols)
    {
        switch (expression)
        {
            case AlgolVariable variable: RequireDeclared(variable.Name, variable.Line, variable.Column, symbols); break;
            case AlgolUnary unary: ValidateExpression(unary.Operand, symbols); break;
            case AlgolBinary binary:
                if (IsRelation(binary.Operator)) Fail("Relational operators are supported only in IF conditions.", binary.Line, binary.Column);
                ValidateExpression(binary.Left, symbols);
                ValidateExpression(binary.Right, symbols);
                break;
        }
    }

    private static bool IsRelation(string op) => op is "=" or "<>" or "!=" or "<" or "<=" or ">" or ">=";
    private static void RequireDeclared(string name, int line, int column, IReadOnlySet<string> symbols)
    {
        if (!symbols.Contains(name)) Fail($"'{name}' has not been declared.", line, column);
    }
    [DoesNotReturn]
    private static void Fail(string message, int line, int column) =>
        throw new LanguageSyntaxException(new LanguageDiagnostic(message, line, column));

    private sealed class Parser(IReadOnlyList<AlgolToken> tokens)
    {
        private int _position;

        public AlgolProgram ParseProgram()
        {
            ExpectWord("BEGIN", "An outer BEGIN is required.");
            var declarations = new List<AlgolDeclaration>();
            while (PeekWord("INTEGER") || PeekWord("REAL"))
            {
                AlgolToken type = Current;
                _position++;
                AlgolType kind = type.Text.Equals("INTEGER", StringComparison.OrdinalIgnoreCase) ? AlgolType.Integer : AlgolType.Real;
                var names = new List<string> { Expect(AlgolTokenKind.Identifier, "Variable name expected after type declaration.").Text };
                while (Match(AlgolTokenKind.Comma)) names.Add(Expect(AlgolTokenKind.Identifier, "Variable name expected after comma.").Text);
                Expect(AlgolTokenKind.Semicolon, "Declarations must end with ';'.");
                declarations.Add(new AlgolDeclaration(kind, names, type.Line, type.Column));
            }
            List<AlgolStatement> statements = ParseStatementSequence("END");
            ExpectWord("END", "The outer block is missing END.");
            Match(AlgolTokenKind.Period);
            if (Current.Kind != AlgolTokenKind.End) Error("Unexpected text after the outer END.");
            return new AlgolProgram(declarations, statements);
        }

        private List<AlgolStatement> ParseStatementSequence(string terminator)
        {
            var statements = new List<AlgolStatement>();
            while (!PeekWord(terminator))
            {
                if (Current.Kind == AlgolTokenKind.End) Error($"Expected {terminator} before end of source.");
                if (PeekWord("ELSE")) break;
                statements.Add(ParseStatement());
                if (Match(AlgolTokenKind.Semicolon))
                {
                    if (PeekWord(terminator) || PeekWord("ELSE")) break;
                    continue;
                }
                if (!PeekWord(terminator) && !PeekWord("ELSE")) Error("Statements must be separated by semicolons.");
            }
            return statements;
        }

        private AlgolStatement ParseStatement()
        {
            if (PeekWord("IF")) return ParseIf();
            if (PeekWord("BEGIN"))
            {
                AlgolToken start = Current;
                _position++;
                List<AlgolStatement> nested = ParseStatementSequence("END");
                ExpectWord("END", "Nested BEGIN block is missing END.");
                return new AlgolBlock(nested, start.Line, start.Column);
            }
            if (PeekWord("PRINT") || PeekWord("OUT"))
            {
                AlgolToken start = Current;
                _position++;
                Expect(AlgolTokenKind.LeftParen, "PRINT and OUT use the form PRINT(expression) or OUT(expression).");
                AlgolExpression value = ParseExpression();
                Expect(AlgolTokenKind.RightParen, "Expected ')' after output expression.");
                return new AlgolPrint(value, start.Line, start.Column);
            }
            AlgolToken target = Expect(AlgolTokenKind.Identifier, "Expected assignment, PRINT, OUT, IF, or BEGIN.");
            Expect(AlgolTokenKind.Assign, "Assignments use ':='.");
            return new AlgolAssignment(target.Text, ParseExpression(), target.Line, target.Column);
        }

        private AlgolIf ParseIf()
        {
            AlgolToken start = ExpectWord("IF", "IF expected.");
            AlgolExpression condition = ParseExpression();
            ExpectWord("THEN", "IF condition must be followed by THEN.");
            AlgolStatement thenBranch = ParseStatement();
            AlgolStatement? elseBranch = null;
            if (MatchWord("ELSE")) elseBranch = ParseStatement();
            return new AlgolIf(condition, thenBranch, elseBranch, start.Line, start.Column);
        }

        private AlgolExpression ParseExpression(int minimumPrecedence = 0)
        {
            AlgolExpression left = ParsePrimary();
            bool relationSeen = false;
            while (Precedence(Current.Kind) >= minimumPrecedence)
            {
                AlgolToken operation = Current;
                int precedence = Precedence(operation.Kind);
                if (precedence == 1 && relationSeen) Error("Chained comparisons are not supported.");
                _position++;
                AlgolExpression right = ParseExpression(precedence + 1);
                left = new AlgolBinary(left, Operator(operation), right, operation.Line, operation.Column);
                relationSeen |= precedence == 1;
            }
            return left;
        }

        private AlgolExpression ParsePrimary()
        {
            AlgolToken token = Current;
            if (Match(AlgolTokenKind.Plus)) return new AlgolUnary("+", ParsePrimary(), token.Line, token.Column);
            if (Match(AlgolTokenKind.Minus)) return new AlgolUnary("-", ParsePrimary(), token.Line, token.Column);
            if (Match(AlgolTokenKind.LeftParen))
            {
                AlgolExpression nested = ParseExpression();
                Expect(AlgolTokenKind.RightParen, "Expected ')'.");
                return nested;
            }
            if (Match(AlgolTokenKind.Number)) return new AlgolNumber(token.Text, token.Line, token.Column);
            if (Match(AlgolTokenKind.Identifier)) return new AlgolVariable(token.Text, token.Line, token.Column);
            Error("Expected a number, variable, unary sign, or parenthesized expression.");
            return null!;
        }

        private AlgolToken Current => tokens[Math.Min(_position, tokens.Count - 1)];
        private bool PeekWord(string word) => Current.Kind == AlgolTokenKind.Identifier && Current.Text.Equals(word, StringComparison.OrdinalIgnoreCase);
        private bool MatchWord(string word) { if (!PeekWord(word)) return false; _position++; return true; }
        private AlgolToken ExpectWord(string word, string message)
        {
            if (!PeekWord(word)) Error(message);
            return tokens[_position++];
        }
        private AlgolToken Expect(AlgolTokenKind kind, string message)
        {
            if (Current.Kind != kind) Error(message);
            return tokens[_position++];
        }
        private bool Match(AlgolTokenKind kind) { if (Current.Kind != kind) return false; _position++; return true; }
        private void Error(string message) => throw new LanguageSyntaxException(new LanguageDiagnostic(message, Current.Line, Current.Column));
        private static int Precedence(AlgolTokenKind kind) => kind switch
        {
            AlgolTokenKind.Equal or AlgolTokenKind.NotEqual or AlgolTokenKind.Less or AlgolTokenKind.LessEqual or AlgolTokenKind.Greater or AlgolTokenKind.GreaterEqual => 1,
            AlgolTokenKind.Plus or AlgolTokenKind.Minus => 2,
            AlgolTokenKind.Star or AlgolTokenKind.Slash => 3,
            _ => -1
        };
        private static string Operator(AlgolToken token) => token.Kind switch
        {
            AlgolTokenKind.Equal => "=", AlgolTokenKind.NotEqual => token.Text,
            AlgolTokenKind.Less => "<", AlgolTokenKind.LessEqual => "<=",
            AlgolTokenKind.Greater => ">", AlgolTokenKind.GreaterEqual => ">=", _ => token.Text
        };
    }
}
