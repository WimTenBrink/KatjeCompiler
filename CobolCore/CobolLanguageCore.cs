namespace CobolCore;

public sealed class CobolLanguageCore : ILanguageCore
{
    private static readonly string[] Words = [
        "IDENTIFICATION", "DIVISION", "PROGRAM-ID", "DATA", "WORKING-STORAGE", "SECTION", "PROCEDURE", "PIC", "PICTURE",
        "VALUE", "IS", "DISPLAY", "ACCEPT", "MOVE", "TO", "COMPUTE", "ADD", "SUBTRACT", "FROM", "MULTIPLY", "BY",
        "DIVIDE", "INTO", "IF", "ELSE", "END-IF", "STOP", "RUN", "GOBACK", "CONTINUE", "WITH", "NO", "ADVANCING"
    ];
    private static readonly SyntaxHighlightingRule[] Rules = [
        new(@"\b(IDENTIFICATION|DIVISION|PROGRAM-ID|DATA|WORKING-STORAGE|SECTION|PROCEDURE|PIC|PICTURE|VALUE|IS|TO|FROM|BY|INTO|IF|ELSE|END-IF|STOP|RUN|GOBACK|CONTINUE|WITH|NO|ADVANCING)\b", SyntaxTokenCategory.Keyword),
        new(@"\b(DISPLAY|ACCEPT|MOVE|COMPUTE|ADD|SUBTRACT|MULTIPLY|DIVIDE)\b", SyntaxTokenCategory.Function),
        new(@"\b(01|77|9(?:\(\d+\))?(?:V9(?:\(\d+\))?)?|X(?:\(\d+\))?|A(?:\(\d+\))?)\b", SyntaxTokenCategory.Type),
        new(@"\b\d+(?:\.\d+)?\b", SyntaxTokenCategory.Number),
        new("'(?:''|[^'])*'|\"(?:\"\"|[^\"])*\"", SyntaxTokenCategory.String),
        new(@"\*>.*$", SyntaxTokenCategory.Comment)
    ];

    public string Id => "cobol";
    public string Name => "COBOL";
    public IReadOnlyList<string> SourceExtensions => [".cob", ".cbl"];
    public IReadOnlyList<string> CompletionWords => Words;
    public IReadOnlyList<SyntaxHighlightingRule> HighlightingRules => Rules;

    public string GenerateC(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new Translator(source).Translate();
    }

    public string GetManualMarkdown()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("CobolCore.Manual.md")
            ?? throw new InvalidOperationException("The COBOL language manual resource is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private sealed class Translator
    {
        private sealed record Variable(string Name, string CName, bool IsString);
        private enum TokenKind { Word, Number, String, Symbol }
        private readonly record struct Token(TokenKind Kind, string Text, int Line, int Column);
        private static readonly Regex DeclarationPattern = new(
            @"^\s*(?<level>01|77)\s+(?<name>[A-Z][A-Z0-9-]*)\s+(?:PIC|PICTURE)\s+(?<picture>(?:X|A)(?:\(\d+\))?|S?9(?:\(\d+\))?(?:V9(?:\(\d+\))?)?)\s*(?:VALUE\s+(?:IS\s+)?(?<value>.+?))?\s*\.?\s*$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private readonly string _source;
        private readonly List<Variable> _variables = [];
        private readonly Dictionary<string, Variable> _variablesByName = new(StringComparer.OrdinalIgnoreCase);
        private readonly StringBuilder _body = new();
        private readonly List<(Variable Variable, string Value)> _initializers = [];
        private int _indent = 1;
        private int _ifDepth;
        private bool _lastStatementTerminatesProgram;

        public Translator(string source) => _source = source;

        public string Translate()
        {
            bool inProcedure = false;
            string[] lines = _source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
            for (int index = 0; index < lines.Length; index++)
            {
                int lineNumber = index + 1;
                string line = RemoveComment(lines[index]).Trim();
                if (line.Length == 0) continue;
                if (!inProcedure)
                {
                    if (Regex.IsMatch(line, @"^PROCEDURE\s+DIVISION\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    {
                        inProcedure = true;
                        continue;
                    }
                    Match declaration = DeclarationPattern.Match(line);
                    if (declaration.Success)
                    {
                        AddVariable(declaration, lineNumber);
                        continue;
                    }
                    if (Regex.IsMatch(line, @"^\d{2}\s+", RegexOptions.CultureInvariant))
                        Fail("Only elementary level 01 and 77 PIC declarations are supported.", lineNumber, 1);
                    continue;
                }
                if (Regex.IsMatch(line, @"^END\s+PROGRAM\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) continue;
                if (Regex.IsMatch(line, @"^[A-Z0-9-]+\s+SECTION\s*\.?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) continue;
                TranslateStatement(line, lineNumber);
            }

            if (!inProcedure) Fail("Expected PROCEDURE DIVISION.", Math.Max(1, lines.Length), 1);
            if (_ifDepth != 0) Fail("An IF statement is missing END-IF.", lines.Length, 1);

            var output = new StringBuilder();
            output.AppendLine("/* Generated by the KatjeCompiler COBOL translator. */");
            output.AppendLine("int main(void) {");
            foreach (Variable variable in _variables)
                output.Append("    ").AppendLine(variable.IsString
                    ? $"char {variable.CName}[4096] = {{0}};"
                    : $"double {variable.CName} = 0;");
            foreach ((Variable variable, string value) in _initializers)
                output.Append("    snprintf(").Append(variable.CName).Append(", sizeof ").Append(variable.CName).Append(", \"%s\", ")
                    .Append(EscapeCString(value)).AppendLine(");");
            output.Append(_body);
            if (!_lastStatementTerminatesProgram) output.AppendLine("    return 0;");
            output.AppendLine("}");
            return output.ToString();
        }

        private void AddVariable(Match declaration, int line)
        {
            string sourceName = declaration.Groups["name"].Value;
            string cName = "cob_" + sourceName.ToLowerInvariant().Replace('-', '_');
            bool isString = declaration.Groups["picture"].Value.StartsWith('X') || declaration.Groups["picture"].Value.StartsWith('A');
            if (_variablesByName.ContainsKey(sourceName)) Fail($"Duplicate data name '{sourceName}'.", line, 1);
            var variable = new Variable(sourceName, cName, isString);
            _variables.Add(variable);
            _variablesByName.Add(sourceName, variable);

            string initialValue = declaration.Groups["value"].Value.Trim();
            if (initialValue.Length == 0) return;
            if (isString)
            {
                if (!TryParseString(initialValue, out string value)) Fail("String PIC items require a quoted VALUE literal.", line, 1);
                _initializers.Add((variable, value));
                return;
            }
            if (!double.TryParse(initialValue, NumberStyles.Float, CultureInfo.InvariantCulture, out double numericValue))
                Fail("Numeric PIC items require a numeric VALUE literal.", line, 1);
            _body.Append("    ").Append(cName).Append(" = ").Append(numericValue.ToString("R", CultureInfo.InvariantCulture)).AppendLine(";");
        }

        private void TranslateStatement(string statement, int line)
        {
            statement = RemoveTrailingPeriod(statement.Trim());
            if (statement.Length == 0) return;
            List<Token> tokens = Tokenize(statement, line);
            if (tokens.Count == 0) return;
            _lastStatementTerminatesProgram = false;
            string keyword = tokens[0].Text.ToUpperInvariant();
            switch (keyword)
            {
                case "DISPLAY": TranslateDisplay(tokens, line); break;
                case "ACCEPT": TranslateAccept(tokens, line); break;
                case "MOVE": TranslateMove(tokens, line); break;
                case "COMPUTE": TranslateCompute(tokens, line); break;
                case "ADD": TranslateArithmetic(tokens, line, "TO", "+"); break;
                case "SUBTRACT": TranslateArithmetic(tokens, line, "FROM", "-"); break;
                case "MULTIPLY": TranslateArithmetic(tokens, line, "BY", "*"); break;
                case "DIVIDE": TranslateArithmetic(tokens, line, "INTO", "/"); break;
                case "IF": TranslateIf(tokens, line); break;
                case "ELSE":
                    RequireCount(tokens, 1, line, "ELSE takes no operands.");
                    if (_ifDepth == 0) Fail("ELSE has no matching IF.", line, tokens[0].Column);
                    _indent--;
                    AppendLine("} else {");
                    _indent++;
                    break;
                case "END-IF":
                    RequireCount(tokens, 1, line, "END-IF takes no operands.");
                    if (_ifDepth == 0) Fail("END-IF has no matching IF.", line, tokens[0].Column);
                    _indent--;
                    AppendLine("}");
                    _ifDepth--;
                    break;
                case "STOP":
                    if (tokens.Count != 2 || !tokens[1].Text.Equals("RUN", StringComparison.OrdinalIgnoreCase)) Fail("Expected STOP RUN.", line, tokens[0].Column);
                    _lastStatementTerminatesProgram = true;
                    AppendLine("return 0;");
                    break;
                case "GOBACK":
                    RequireCount(tokens, 1, line, "GOBACK takes no operands.");
                    _lastStatementTerminatesProgram = true;
                    AppendLine("return 0;");
                    break;
                case "CONTINUE":
                    RequireCount(tokens, 1, line, "CONTINUE takes no operands.");
                    AppendLine(";");
                    break;
                default: Fail($"Unsupported COBOL statement '{tokens[0].Text}'.", line, tokens[0].Column); break;
            }
        }

        private void TranslateDisplay(IReadOnlyList<Token> tokens, int line)
        {
            int end = tokens.Count;
            bool noAdvancing = end >= 3 && tokens[^3].Text.Equals("WITH", StringComparison.OrdinalIgnoreCase) &&
                tokens[^2].Text.Equals("NO", StringComparison.OrdinalIgnoreCase) && tokens[^1].Text.Equals("ADVANCING", StringComparison.OrdinalIgnoreCase);
            if (noAdvancing) end -= 3;
            for (int index = 1; index < end; index++)
            {
                Token token = tokens[index];
                if (token.Text == ",") continue;
                if (token.Kind == TokenKind.String)
                    AppendLine($"rb_console_write_text({EscapeCString(token.Text)});");
                else if (token.Kind == TokenKind.Number)
                    AppendLine($"rb_console_write_number({NormalizeNumber(token.Text)});");
                else if (token.Kind == TokenKind.Word)
                {
                    Variable variable = FindVariable(token, line);
                    AppendLine(variable.IsString
                        ? $"rb_console_write_text({variable.CName});"
                        : $"rb_console_write_number({variable.CName});");
                }
                else Fail("DISPLAY supports quoted literals, data names, and numeric literals as operands.", line, token.Column);
            }
            if (!noAdvancing) AppendLine("rb_console_newline();");
        }

        private void TranslateAccept(IReadOnlyList<Token> tokens, int line)
        {
            if (tokens.Count != 2 || tokens[1].Kind != TokenKind.Word) Fail("Expected ACCEPT followed by one data name.", line, tokens[0].Column);
            Variable variable = FindVariable(tokens[1], line);
            AppendLine(variable.IsString
                ? $"if (!rb_console_read_line({variable.CName}, sizeof {variable.CName})) {variable.CName}[0] = 0;"
                : $"if (!rb_console_read_number(&{variable.CName})) {variable.CName} = 0;");
        }

        private void TranslateMove(IReadOnlyList<Token> tokens, int line)
        {
            int toIndex = FindWord(tokens, "TO", 1);
            if (toIndex != 2 || toIndex != tokens.Count - 2 || tokens[^1].Kind != TokenKind.Word)
                Fail("Expected MOVE value TO data-name.", line, tokens[0].Column);
            Token source = tokens[1];
            Variable target = FindVariable(tokens[^1], line);
            if (target.IsString)
            {
                string value = source.Kind switch
                {
                    TokenKind.String => EscapeCString(source.Text),
                    TokenKind.Word when FindVariable(source, line).IsString => FindVariable(source, line).CName,
                    _ => throw Error("MOVE to a string item requires a string literal or string data name.", line, source.Column)
                };
                AppendLine($"snprintf({target.CName}, sizeof {target.CName}, \"%s\", {value});");
            }
            else
            {
                string value = source.Kind switch
                {
                    TokenKind.Number => NormalizeNumber(source.Text),
                    TokenKind.Word when !FindVariable(source, line).IsString => FindVariable(source, line).CName,
                    _ => throw Error("MOVE to a numeric item requires a numeric literal or numeric data name.", line, source.Column)
                };
                AppendLine($"{target.CName} = {value};");
            }
        }

        private void TranslateCompute(IReadOnlyList<Token> tokens, int line)
        {
            if (tokens.Count < 4 || tokens[1].Kind != TokenKind.Word || tokens[2].Text != "=")
                Fail("Expected COMPUTE data-name = numeric-expression.", line, tokens[0].Column);
            Variable target = FindVariable(tokens[1], line);
            if (target.IsString) Fail("COMPUTE target must be numeric.", line, tokens[1].Column);
            AppendLine($"{target.CName} = {EmitExpression(tokens.Skip(3).ToArray(), line)};");
        }

        private void TranslateArithmetic(IReadOnlyList<Token> tokens, int line, string separator, string operation)
        {
            int separatorIndex = FindWord(tokens, separator, 1);
            if (separatorIndex != 2 || separatorIndex != tokens.Count - 2 || tokens[1].Kind is not (TokenKind.Number or TokenKind.Word) || tokens[^1].Kind != TokenKind.Word)
                Fail($"Expected {tokens[0].Text} value {separator} data-name.", line, tokens[0].Column);
            Variable target = FindVariable(tokens[^1], line);
            if (target.IsString) Fail($"{tokens[0].Text} target must be numeric.", line, tokens[^1].Column);
            string operand = tokens[1].Kind == TokenKind.Number
                ? NormalizeNumber(tokens[1].Text)
                : RequireNumericVariable(tokens[1], line).CName;
            AppendLine($"{target.CName} {operation}= {operand};");
        }

        private void TranslateIf(IReadOnlyList<Token> tokens, int line)
        {
            if (tokens.Count != 4 || tokens[1].Kind != TokenKind.Word || tokens[3].Kind is not (TokenKind.Number or TokenKind.Word))
                Fail("IF supports a numeric data name, one comparison operator, and a numeric literal or data name.", line, tokens[0].Column);
            Variable left = RequireNumericVariable(tokens[1], line);
            string right = tokens[3].Kind == TokenKind.Number
                ? NormalizeNumber(tokens[3].Text)
                : RequireNumericVariable(tokens[3], line).CName;
            string comparison = tokens[2].Text switch
            {
                "=" => "==", "<" => "<", ">" => ">", "<=" => "<=", ">=" => ">=", "<>" => "!=",
                _ => throw Error("Unsupported IF comparison operator.", line, tokens[2].Column)
            };
            AppendLine($"if ({left.CName} {comparison} {right}) {{");
            _indent++;
            _ifDepth++;
        }

        private string EmitExpression(IReadOnlyList<Token> tokens, int line)
        {
            if (tokens.Count == 0) Fail("Expected a numeric expression.", line, 1);
            var output = new StringBuilder();
            foreach (Token token in tokens)
            {
                if (token.Kind == TokenKind.Number) output.Append(NormalizeNumber(token.Text));
                else if (token.Kind == TokenKind.Word) output.Append(RequireNumericVariable(token, line).CName);
                else if (token.Text is "+" or "-" or "*" or "/" or "(" or ")") output.Append(token.Text);
                else Fail("Unsupported token in numeric expression.", line, token.Column);
                output.Append(' ');
            }
            return output.ToString();
        }

        private Variable RequireNumericVariable(Token token, int line)
        {
            Variable variable = FindVariable(token, line);
            if (variable.IsString) Fail($"Data name '{token.Text}' is not numeric.", line, token.Column);
            return variable;
        }

        private Variable FindVariable(Token token, int line) => _variablesByName.TryGetValue(token.Text, out Variable? variable)
            ? variable
            : throw Error($"Data name '{token.Text}' is not declared.", line, token.Column);

        private void AppendLine(string text)
        {
            _body.Append(' ', _indent * 4).AppendLine(text);
        }

        private static List<Token> Tokenize(string text, int line)
        {
            var tokens = new List<Token>();
            for (int index = 0; index < text.Length;)
            {
                char current = text[index];
                if (char.IsWhiteSpace(current)) { index++; continue; }
                int start = index;
                if (current is '\'' or '"')
                {
                    char quote = current;
                    index++;
                    var value = new StringBuilder();
                    bool closed = false;
                    while (index < text.Length)
                    {
                        if (text[index] == quote)
                        {
                            if (index + 1 < text.Length && text[index + 1] == quote) { value.Append(quote); index += 2; continue; }
                            index++;
                            closed = true;
                            break;
                        }
                        value.Append(text[index++]);
                    }
                    if (!closed) throw Error("Unterminated COBOL string literal.", line, start + 1);
                    tokens.Add(new Token(TokenKind.String, value.ToString(), line, start + 1));
                    continue;
                }
                if (char.IsAsciiDigit(current))
                {
                    index++;
                    while (index < text.Length && char.IsAsciiDigit(text[index])) index++;
                    if (index + 1 < text.Length && text[index] == '.' && char.IsAsciiDigit(text[index + 1]))
                    {
                        index++;
                        while (index < text.Length && char.IsAsciiDigit(text[index])) index++;
                    }
                    if (index < text.Length && text[index] is 'e' or 'E')
                    {
                        int exponentStart = index++;
                        if (index < text.Length && text[index] is '+' or '-') index++;
                        int exponentDigits = index;
                        while (index < text.Length && char.IsAsciiDigit(text[index])) index++;
                        if (exponentDigits == index) index = exponentStart;
                    }
                    tokens.Add(new Token(TokenKind.Number, text[start..index], line, start + 1));
                    continue;
                }
                if (char.IsAsciiLetter(current))
                {
                    index++;
                    while (index < text.Length && (char.IsAsciiLetterOrDigit(text[index]) || text[index] == '-')) index++;
                    tokens.Add(new Token(TokenKind.Word, text[start..index], line, start + 1));
                    continue;
                }
                if (current is '<' or '>')
                {
                    index++;
                    if (index < text.Length && (text[index] == '=' || current == '<' && text[index] == '>')) index++;
                    tokens.Add(new Token(TokenKind.Symbol, text[start..index], line, start + 1));
                    continue;
                }
                if (current is '.' or ',' or '=' or '+' or '-' or '*' or '/' or '(' or ')')
                {
                    index++;
                    tokens.Add(new Token(TokenKind.Symbol, current.ToString(), line, start + 1));
                    continue;
                }
                throw Error($"Unexpected character '{current}'.", line, start + 1);
            }
            return tokens;
        }

        private static string RemoveComment(string line)
        {
            char quote = '\0';
            for (int index = 0; index < line.Length; index++)
            {
                char current = line[index];
                if (quote != '\0')
                {
                    if (current == quote)
                    {
                        if (index + 1 < line.Length && line[index + 1] == quote) { index++; continue; }
                        quote = '\0';
                    }
                }
                else if (current is '\'' or '"') quote = current;
                else if (current == '*' && index + 1 < line.Length && line[index + 1] == '>') return line[..index];
            }
            return line;
        }

        private static string RemoveTrailingPeriod(string statement)
        {
            if (!statement.EndsWith(".", StringComparison.Ordinal)) return statement;
            char quote = '\0';
            for (int index = 0; index < statement.Length - 1; index++)
            {
                if (quote != '\0')
                {
                    if (statement[index] == quote)
                    {
                        if (index + 1 < statement.Length - 1 && statement[index + 1] == quote) index++;
                        else quote = '\0';
                    }
                }
                else if (statement[index] is '\'' or '"') quote = statement[index];
            }
            return quote == '\0' ? statement[..^1].TrimEnd() : statement;
        }

        private static int FindWord(IReadOnlyList<Token> tokens, string word, int start)
        {
            for (int index = start; index < tokens.Count; index++)
                if (tokens[index].Kind == TokenKind.Word && tokens[index].Text.Equals(word, StringComparison.OrdinalIgnoreCase)) return index;
            return -1;
        }

        private static void RequireCount(IReadOnlyList<Token> tokens, int count, int line, string message)
        {
            if (tokens.Count != count) Fail(message, line, tokens[0].Column);
        }

        private static string NormalizeNumber(string value) =>
            double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                ? number.ToString("R", CultureInfo.InvariantCulture)
                : throw new FormatException($"Invalid COBOL numeric literal '{value}'.");

        private static bool TryParseString(string value, out string parsed)
        {
            parsed = string.Empty;
            if (value.Length < 2 || value[0] is not ('\'' or '"') || value[^1] != value[0]) return false;
            char quote = value[0];
            parsed = value[1..^1].Replace(new string(quote, 2), quote.ToString(), StringComparison.Ordinal);
            return true;
        }

        private static string EscapeCString(string value) => "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal).Replace("\t", "\\t", StringComparison.Ordinal) + "\"";

        private static LanguageSyntaxException Error(string message, int line, int column) => new(new LanguageDiagnostic(message, line, column));
        private static void Fail(string message, int line, int column) => throw Error(message, line, column);
    }
}
