namespace Fortran77Core.Parsing;

internal static class FortranParser
{
    public static FortranProgram Parse(IReadOnlyList<IReadOnlyList<FortranToken>> lines)
    {
        var parser = new Parser(lines);
        FortranProgram program = parser.ParseProgram();
        Validate(program);
        return program;
    }

    private static void Validate(FortranProgram program)
    {
        var symbols = new Dictionary<string, FortranDeclaration>(StringComparer.OrdinalIgnoreCase);
        bool executableSeen = false;
        foreach (FortranStatement statement in Flatten(program.Statements))
        {
            if (statement is FortranDeclaration declaration)
            {
                if (executableSeen) Fail("Declarations must precede executable statements.", declaration.Line, declaration.Column);
                foreach (string name in declaration.Names)
                {
                    if (!symbols.TryAdd(name, declaration)) Fail($"'{name}' is declared more than once.", declaration.Line, declaration.Column);
                }
            }
            else executableSeen = true;
        }
        foreach (FortranStatement statement in program.Statements) ValidateStatement(statement, symbols);
    }

    private static IEnumerable<FortranStatement> Flatten(IEnumerable<FortranStatement> statements)
    {
        foreach (FortranStatement statement in statements)
        {
            yield return statement;
            if (statement is FortranIf conditional)
                foreach (FortranStatement nested in Flatten(conditional.Body)) yield return nested;
        }
    }

    private static void ValidateStatement(FortranStatement statement, IReadOnlyDictionary<string, FortranDeclaration> symbols)
    {
        switch (statement)
        {
            case FortranAssignment assignment:
                RequireDeclared(assignment.Name, assignment.Line, assignment.Column, symbols);
                ValidateExpression(assignment.Value, symbols);
                break;
            case FortranPrint print:
                foreach (FortranExpression value in print.Values) ValidateExpression(value, symbols);
                break;
            case FortranIf conditional:
                if (conditional.Condition is not FortranBinary condition || !IsRelation(condition.Operator))
                    throw new LanguageSyntaxException(new LanguageDiagnostic("IF requires a single relational comparison.", conditional.Line, conditional.Column));
                ValidateExpression(condition.Left, symbols);
                ValidateExpression(condition.Right, symbols);
                foreach (FortranStatement child in conditional.Body) ValidateStatement(child, symbols);
                break;
        }
    }

    private static void ValidateExpression(FortranExpression expression, IReadOnlyDictionary<string, FortranDeclaration> symbols)
    {
        switch (expression)
        {
            case FortranVariable variable: RequireDeclared(variable.Name, variable.Line, variable.Column, symbols); break;
            case FortranUnary unary: ValidateExpression(unary.Operand, symbols); break;
            case FortranBinary binary:
                if (IsRelation(binary.Operator)) Fail("Relational operators are supported only in IF conditions.", binary.Line, binary.Column);
                ValidateExpression(binary.Left, symbols);
                ValidateExpression(binary.Right, symbols);
                break;
        }
    }

    private static bool IsRelation(string op) => op is "=" or "/=" or "<" or "<=" or ">" or ">=";

    private static void RequireDeclared(string name, int line, int column, IReadOnlyDictionary<string, FortranDeclaration> symbols)
    {
        if (!symbols.ContainsKey(name)) Fail($"'{name}' has not been declared.", line, column);
    }

    [DoesNotReturn]
    private static void Fail(string message, int line, int column) =>
        throw new LanguageSyntaxException(new LanguageDiagnostic(message, line, column));

    private sealed class Parser(IReadOnlyList<IReadOnlyList<FortranToken>> lines)
    {
        private int _lineIndex;

        public FortranProgram ParseProgram()
        {
            int header = FindNextNonEmptyLine(0);
            if (header < 0) Fail("A PROGRAM statement is required.", 1, 1);
            _lineIndex = header;
            var head = new LineParser(lines[_lineIndex]);
            FortranToken first = head.ExpectWord("PROGRAM", "A PROGRAM statement is required.");
            FortranToken name = head.Expect(FortranTokenKind.Identifier, "Program name expected.");
            head.ExpectEnd();
            _lineIndex++;
            List<FortranStatement> statements = ParseStatements(stopAtEndIf: false, out bool foundEnd);
            if (!foundEnd) Fail("An END statement is required.", first.Line, first.Column);
            for (; _lineIndex < lines.Count; _lineIndex++)
                if (HasTokens(lines[_lineIndex])) Fail("Unexpected source after END.", lines[_lineIndex][0].Line, lines[_lineIndex][0].Column);
            return new FortranProgram(name.Text, statements);
        }

        private List<FortranStatement> ParseStatements(bool stopAtEndIf, out bool foundEnd)
        {
            var statements = new List<FortranStatement>();
            foundEnd = false;
            while (_lineIndex < lines.Count)
            {
                IReadOnlyList<FortranToken> line = lines[_lineIndex];
                if (!HasTokens(line)) { _lineIndex++; continue; }
                if (IsWord(line, "END"))
                {
                    if (line.Count > 1 && IsWord(line, "END", "IF"))
                    {
                        if (!stopAtEndIf) Fail("END IF has no matching IF.", line[0].Line, line[0].Column);
                        var endIf = new LineParser(line);
                        endIf.ExpectWord("END", "END expected.");
                        endIf.ExpectWord("IF", "IF expected after END.");
                        endIf.ExpectEnd();
                        _lineIndex++;
                        return statements;
                    }
                    if (stopAtEndIf) Fail("IF block is missing END IF.", line[0].Line, line[0].Column);
                    var end = new LineParser(line);
                    end.ExpectWord("END", "END expected.");
                    if (end.MatchWord("PROGRAM")) end.Match(FortranTokenKind.Identifier);
                    end.ExpectEnd();
                    _lineIndex++;
                    foundEnd = true;
                    return statements;
                }

                var row = new LineParser(line);
                if (row.PeekWord("IF"))
                {
                    statements.Add(ParseIf(row));
                    continue;
                }
                statements.Add(ParseSimpleStatement(row));
                row.ExpectEnd();
                _lineIndex++;
            }
            if (stopAtEndIf) Fail("IF block is missing END IF.", lines.Count == 0 ? 1 : lines[^1].LastOrDefault()?.Line ?? 1, 1);
            return statements;
        }

        private FortranIf ParseIf(LineParser row)
        {
            FortranToken start = row.ExpectWord("IF", "IF expected.");
            row.Expect(FortranTokenKind.LeftParen, "IF condition must begin with '('.");
            FortranExpression condition = row.ParseExpression();
            row.Expect(FortranTokenKind.RightParen, "IF condition must end with ')'.");
            row.ExpectWord("THEN", "Only block IF (... ) THEN is supported.");
            row.ExpectEnd();
            _lineIndex++;
            List<FortranStatement> body = ParseStatements(stopAtEndIf: true, out _);
            return new FortranIf(condition, body, start.Line, start.Column);
        }

        private static FortranStatement ParseSimpleStatement(LineParser row)
        {
            FortranToken start = row.Current;
            if (row.MatchWord("INTEGER")) return ParseDeclaration(row, FortranType.Integer, start);
            if (row.MatchWord("REAL")) return ParseDeclaration(row, FortranType.Real, start);
            if (row.MatchWord("DOUBLE"))
            {
                row.ExpectWord("PRECISION", "DOUBLE must be followed by PRECISION.");
                return ParseDeclaration(row, FortranType.DoublePrecision, start);
            }
            if (row.MatchWord("PRINT"))
            {
                row.Expect(FortranTokenKind.Star, "PRINT must use the supported form PRINT *.");
                row.Expect(FortranTokenKind.Comma, "PRINT * must be followed by a comma.");
                var values = new List<FortranExpression> { row.ParseExpression() };
                while (row.Match(FortranTokenKind.Comma)) values.Add(row.ParseExpression());
                return new FortranPrint(values, start.Line, start.Column);
            }
            FortranToken target = row.Expect(FortranTokenKind.Identifier, "Expected a declaration, assignment, PRINT, or IF statement.");
            row.Expect(FortranTokenKind.Equal, "Assignment must use '='.");
            return new FortranAssignment(target.Text, row.ParseExpression(), target.Line, target.Column);
        }

        private static FortranDeclaration ParseDeclaration(LineParser row, FortranType type, FortranToken start)
        {
            var names = new List<string> { row.Expect(FortranTokenKind.Identifier, "Variable name expected.").Text };
            while (row.Match(FortranTokenKind.Comma)) names.Add(row.Expect(FortranTokenKind.Identifier, "Variable name expected after comma.").Text);
            return new FortranDeclaration(type, names, start.Line, start.Column);
        }

        private static bool HasTokens(IReadOnlyList<FortranToken> tokens) => tokens.Any(token => token.Kind != FortranTokenKind.EndOfLine);
        private static bool IsWord(IReadOnlyList<FortranToken> tokens, string first, string? second = null) =>
            tokens.Count >= (second is null ? 1 : 2) && tokens[0].Text.Equals(first, StringComparison.OrdinalIgnoreCase) &&
            (second is null || tokens[1].Text.Equals(second, StringComparison.OrdinalIgnoreCase));
        private int FindNextNonEmptyLine(int start)
        {
            for (int i = start; i < lines.Count; i++) if (HasTokens(lines[i])) return i;
            return -1;
        }
    }

    private sealed class LineParser
    {
        private readonly IReadOnlyList<FortranToken> _tokens;
        private int _position;
        public LineParser(IReadOnlyList<FortranToken> tokens) => _tokens = tokens;
        public FortranToken Current => Peek(0);
        public bool PeekWord(string word) => Current.Kind == FortranTokenKind.Identifier && Current.Text.Equals(word, StringComparison.OrdinalIgnoreCase);
        public FortranToken ExpectWord(string word, string message)
        {
            if (!PeekWord(word)) Error(message);
            return _tokens[_position++];
        }
        public bool MatchWord(string word) { if (!PeekWord(word)) return false; _position++; return true; }
        public FortranToken Expect(FortranTokenKind kind, string message)
        {
            if (Current.Kind != kind) Error(message);
            return _tokens[_position++];
        }
        public bool Match(FortranTokenKind kind) { if (Current.Kind != kind) return false; _position++; return true; }
        public void ExpectEnd() { if (Current.Kind != FortranTokenKind.EndOfLine) Error($"Unexpected token '{Current.Text}'."); }

        public FortranExpression ParseExpression(int minimumPrecedence = 0)
        {
            FortranExpression left = ParsePrimary();
            bool relationSeen = false;
            while (Precedence(Current.Kind) >= minimumPrecedence)
            {
                FortranToken operation = Current;
                int precedence = Precedence(operation.Kind);
                if (precedence == 1 && relationSeen) Error("Chained comparisons are not supported.");
                _position++;
                FortranExpression right = ParseExpression(precedence + 1);
                left = new FortranBinary(left, Operator(operation), right, operation.Line, operation.Column);
                relationSeen |= precedence == 1;
            }
            return left;
        }

        private FortranExpression ParsePrimary()
        {
            FortranToken token = Current;
            if (Match(FortranTokenKind.Plus)) return new FortranUnary("+", ParsePrimary(), token.Line, token.Column);
            if (Match(FortranTokenKind.Minus)) return new FortranUnary("-", ParsePrimary(), token.Line, token.Column);
            if (Match(FortranTokenKind.LeftParen))
            {
                FortranExpression nested = ParseExpression();
                Expect(FortranTokenKind.RightParen, "Expected ')'.");
                return nested;
            }
            if (Match(FortranTokenKind.Number)) return new FortranNumber(token.Text, token.Line, token.Column);
            if (Match(FortranTokenKind.Identifier)) return new FortranVariable(token.Text, token.Line, token.Column);
            Error("Expected a number, variable, unary sign, or parenthesized expression.");
            return null!;
        }

        private FortranToken Peek(int offset)
        {
            int index = Math.Min(_position + offset, _tokens.Count - 1);
            return _tokens[index];
        }
        private void Error(string message) => throw new LanguageSyntaxException(new LanguageDiagnostic(message, Current.Line, Current.Column));
        private static int Precedence(FortranTokenKind kind) => kind switch
        {
            FortranTokenKind.Equal or FortranTokenKind.NotEqual or FortranTokenKind.Less or FortranTokenKind.LessEqual or FortranTokenKind.Greater or FortranTokenKind.GreaterEqual => 1,
            FortranTokenKind.Plus or FortranTokenKind.Minus => 2,
            FortranTokenKind.Star or FortranTokenKind.Slash => 3,
            _ => -1
        };
        private static string Operator(FortranToken token) => token.Kind switch
        {
            FortranTokenKind.Equal => "=", FortranTokenKind.NotEqual => "/=", FortranTokenKind.Less => "<",
            FortranTokenKind.LessEqual => "<=", FortranTokenKind.Greater => ">", FortranTokenKind.GreaterEqual => ">=",
            _ => token.Text
        };
    }
}
