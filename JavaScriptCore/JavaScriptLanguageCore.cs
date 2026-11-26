namespace JavaScriptCore;

public sealed class JavaScriptLanguageCore : ILanguageCore
{
    private static readonly string[] Words = ["let", "const", "var", "function", "return", "if", "else", "while", "for", "switch", "case", "default", "break", "continue", "console.log", "print", "readline", "true", "false"];
    private static readonly SyntaxHighlightingRule[] Rules =
    [
        new(@"\b(let|const|var|function|return|if|else|while|for|switch|case|default|break|continue|new|class|extends|this|super|async|await)\b", SyntaxTokenCategory.Keyword),
        new(@"\b(console\.log|[A-Za-z_$][A-Za-z0-9_$]*\s*(?=\())", SyntaxTokenCategory.Function),
        new(@"\b\d+(?:\.\d*)?(?:[eE][+-]?\d+)?", SyntaxTokenCategory.Number),
        new("\"(?:\\\\.|[^\"\\\\])*\"|'(?:\\\\.|[^'\\\\])*'", SyntaxTokenCategory.String),
        new(@"//.*$|/\*[\s\S]*?\*/", SyntaxTokenCategory.Comment)
    ];

    public string Id => "javascript-procedural-c11";
    public string Name => "JavaScript (scoped procedural subset)";
    public IReadOnlyList<string> SourceExtensions => [".js", ".mjs"];
    public IReadOnlyList<string> CompletionWords => Words;
    public IReadOnlyList<SyntaxHighlightingRule> HighlightingRules => Rules;

    public string GenerateC(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new ProceduralJavaScriptTranslator(source).Translate();
    }

    public string GetManualMarkdown()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("JavaScriptCore.Manual.md")
            ?? throw new InvalidOperationException("The JavaScript language manual resource is missing.");
        using StreamReader reader = new(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}

internal enum JsTokenKind { Identifier, Number, String, Symbol, End }
internal sealed record JsToken(string Text, JsTokenKind Kind, int Line, int Column);
internal sealed record JsFunction(string Name, IReadOnlyList<string> Parameters, string Body);

internal sealed class JavaScriptTranslator
{
    private readonly string _source;
    private readonly IReadOnlyList<JsToken> _tokens;
    private readonly List<JsFunction> _functions = [];
    private readonly StringBuilder _output = new();
    private int _position;
    private int _indent;
    private bool _inFunction;

    public JavaScriptTranslator(string source) { _source = source; _tokens = Lex(source); }

    public string Translate()
    {
        DiscoverFunctions();
        _position = 0;
        ParseStatements(null);
        StringBuilder result = new("#include <stddef.h>\n");
        result.AppendLine("void rb_console_write_text(const char *text);");
        result.AppendLine("void rb_console_write_number(double value);");
        result.AppendLine("void rb_console_newline(void);");
        result.AppendLine();
        foreach (JsFunction function in _functions)
            result.Append("double ").Append(function.Name).Append('(').Append(ParameterList(function.Parameters)).AppendLine(");");
        if (_functions.Count > 0) result.AppendLine();
        int savedPosition = _position;
        foreach (JsFunction function in _functions)
        {
            _position = FindFunctionBody(function.Name);
            _output.Clear(); _indent = 1; _inFunction = true;
            Expect("{"); ParseStatements("}"); Expect("}");
            result.Append("double ").Append(function.Name).Append('(').Append(ParameterList(function.Parameters)).AppendLine(")");
            result.AppendLine("{"); result.Append(_output); result.AppendLine("    return 0.0;"); result.AppendLine("}"); result.AppendLine();
        }
        _position = 0; _output.Clear(); _indent = 1; _inFunction = false;
        ParseStatements(null);
        result.AppendLine("int main(void)"); result.AppendLine("{"); result.Append(_output); result.AppendLine("    return 0;"); result.AppendLine("}");
        _position = savedPosition;
        return result.ToString();
    }

    private void DiscoverFunctions()
    {
        for (int i = 0; i < _tokens.Count - 1; i++)
        {
            if (_tokens[i].Text != "function") continue;
            JsToken name = _tokens[i + 1];
            if (name.Kind != JsTokenKind.Identifier) Fail("Expected a function name.", name);
            int p = i + 2;
            if (_tokens[p].Text != "(") Fail("Expected '(' after function name.", _tokens[p]);
            p++;
            List<string> args = [];
            while (_tokens[p].Text != ")")
            {
                if (_tokens[p].Kind != JsTokenKind.Identifier) Fail("Expected a simple parameter name.", _tokens[p]);
                args.Add(_tokens[p++].Text);
                if (_tokens[p].Text == ",") p++;
                else if (_tokens[p].Text != ")") Fail("Expected ',' or ')' in parameter list.", _tokens[p]);
            }
            if (_functions.Any(f => f.Name == name.Text)) Fail($"Duplicate function '{name.Text}'.", name);
            _functions.Add(new(name.Text, args, string.Empty));
        }
    }

    private int FindFunctionBody(string name)
    {
        for (int i = 0; i < _tokens.Count; i++)
            if (_tokens[i].Text == "function" && _tokens[i + 1].Text == name)
            {
                int p = i + 2; while (_tokens[p].Text != "{") p++;
                return p;
            }
        throw new InvalidOperationException("Function body was not found.");
    }

    private void ParseStatements(string? stop)
    {
        while (Current.Kind != JsTokenKind.End && (stop is null || !Is(stop)))
        {
            if (Is(";")) { Advance(); continue; }
            if (Is("function")) { ParseFunctionDeclaration(); continue; }
            if (Is("let") || Is("const") || Is("var")) { ParseDeclaration(); continue; }
            if (Is("if")) { ParseIf(); continue; }
            if (Is("while")) { ParseWhile(); continue; }
            if (Is("return")) { ParseReturn(); continue; }
            if (Is("break") || Is("continue")) { string op = Take().Text; WriteLine(op + ";"); OptionalSemicolon(); continue; }
            if (Is("{")) { ParseBlock(); continue; }
            if (Is("class") || Is("new") || Is("this") || Is("super") || Is("async") || Is("await") || Is("=>"))
                Fail("Object-oriented JavaScript, async code, and closures are outside this procedural subset.", Current);
            ParseExpressionStatement();
        }
        if (stop is null && Current.Kind != JsTokenKind.End) Fail("Unexpected trailing source.", Current);
    }

    private void ParseFunctionDeclaration()
    {
        JsToken keyword = Take();
        if (_inFunction) Fail("Nested functions and closures are not supported.", keyword);
        JsToken name = ExpectIdentifier("Expected a function name.");
        Expect("("); List<string> actual = [];
        if (!Is(")")) do { actual.Add(ExpectIdentifier("Expected a parameter name.").Text); if (!Is(",")) break; Advance(); } while (true);
        Expect(")");
        JsFunction? registered = _functions.FirstOrDefault(f => f.Name == name.Text);
        if (registered is null || !registered.Parameters.SequenceEqual(actual)) Fail("Invalid or duplicate function declaration.", name);
        if (!Is("{")) Fail("Expected a function body.", Current);
        SkipBlock();
    }

    private void SkipBlock()
    {
        Expect("{"); int depth = 1;
        while (depth > 0 && Current.Kind != JsTokenKind.End)
        {
            if (Is("{")) depth++; else if (Is("}")) depth--;
            Advance();
        }
        if (depth != 0) Fail("Unterminated block.", Previous);
    }

    private void ParseDeclaration()
    {
        Advance(); JsToken variable = ExpectIdentifier("Expected a variable name.");
        if (Is("=")) { Advance(); WriteLine("double " + variable.Text + " = " + ReadExpression(";") + ";"); }
        else WriteLine("double " + variable.Text + " = 0.0;");
        OptionalSemicolon();
    }

    private void ParseIf()
    {
        Advance(); Expect("("); string condition = ReadExpression(")"); Expect(")");
        WriteLine("if (" + condition + ")"); ParseControlledStatement();
        if (Is("else")) { Advance(); WriteLine("else"); ParseControlledStatement(); }
    }

    private void ParseWhile()
    {
        Advance(); Expect("("); string condition = ReadExpression(")"); Expect(")");
        WriteLine("while (" + condition + ")"); ParseControlledStatement();
    }

    private void ParseControlledStatement()
    {
        if (!Is("{")) Fail("Control-flow bodies must use braces.", Current);
        ParseBlock();
    }

    private void ParseBlock()
    {
        Expect("{"); WriteLine("{"); _indent++; ParseStatements("}"); Expect("}"); _indent--; WriteLine("}");
    }

    private void ParseReturn()
    {
        JsToken token = Take();
        if (!_inFunction) Fail("return is only valid inside a top-level function.", token);
        WriteLine(Is(";") || Is("}") ? "return 0.0;" : "return " + ReadExpression(";") + ";"); OptionalSemicolon();
    }

    private void ParseExpressionStatement()
    {
        List<JsToken> expression = ReadExpressionTokens(";");
        OptionalSemicolon();
        if (expression.Count >= 3 && expression[0].Text == "console" && expression[1].Text == "." && expression[2].Text == "log")
        {
            int open = 3;
            if (expression.Count < 5 || expression[open].Text != "(" || expression[^1].Text != ")") Fail("Expected console.log(expression).", expression[0]);
            List<JsToken> argument = expression.Skip(open + 1).Take(expression.Count - open - 2).ToList();
            if (argument.Count == 1 && argument[0].Kind == JsTokenKind.String) WriteLine("rb_console_write_text(" + ToCString(argument[0]) + ");");
            else WriteLine("rb_console_write_number(" + RenderExpression(argument) + ");");
            WriteLine("rb_console_newline();"); return;
        }
        WriteLine(RenderExpression(expression) + ";");
    }

    private string ReadExpression(string terminator) => RenderExpression(ReadExpressionTokens(terminator));

    private List<JsToken> ReadExpressionTokens(string terminator)
    {
        List<JsToken> list = []; int depth = 0;
        while (Current.Kind != JsTokenKind.End)
        {
            if (depth == 0 && Is(terminator)) break;
            if (Is("(")) depth++; else if (Is(")")) depth--;
            list.Add(Take());
        }
        if (list.Count == 0) Fail("Expected an expression.", Current);
        return list;
    }

    private string RenderExpression(IReadOnlyList<JsToken> tokens)
    {
        for (int index = 0; index + 1 < tokens.Count; index++)
            if (tokens[index].Kind == JsTokenKind.Identifier && tokens[index + 1].Text == "(" && !IsKnownFunction(tokens[index].Text))
                Fail($"Unknown function '{tokens[index].Text}'.", tokens[index]);

        StringBuilder result = new();
        foreach (JsToken token in tokens)
        {
            if (token.Kind == JsTokenKind.String) Fail("String expressions are not part of this numeric procedural subset.", token);
            if (token.Text == "true") result.Append('1');
            else if (token.Text == "false") result.Append('0');
            else if (token.Text == "===") result.Append("==");
            else if (token.Text == "!==") result.Append("!=");
            else if (token.Text is "&&" or "||" or "+" or "-" or "*" or "/" or "%" or "<" or ">" or "<=" or ">=" or "==" or "!=" or "!" or "(" or ")" or "," or "=" or "+=" or "-=" or "++" or "--") result.Append(token.Text);
            else if (token.Kind is JsTokenKind.Identifier or JsTokenKind.Number) result.Append(token.Text);
            else Fail($"Unsupported expression token '{token.Text}'.", token);
        }
        return result.ToString();
    }

    private static string ToCString(JsToken token)
    {
        if (token.Text[0] == '\"') return token.Text;
        string value = token.Text[1..^1].Replace("\\\\", "\\\\\\\\", StringComparison.Ordinal).Replace("\"", "\\\\\"", StringComparison.Ordinal);
        return "\"" + value + "\"";
    }

    private bool IsKnownFunction(string name) => _functions.Any(function => function.Name == name);
    private string ParameterList(IReadOnlyList<string> parameters) => parameters.Count == 0 ? "void" : string.Join(", ", parameters.Select(name => "double " + name));
    private void OptionalSemicolon() { if (Is(";")) Advance(); }
    private void WriteLine(string line) => _output.Append(' ', _indent * 4).AppendLine(line);
    private JsToken ExpectIdentifier(string message) { if (Current.Kind != JsTokenKind.Identifier) Fail(message, Current); return Take(); }
    private JsToken Expect(string text) { if (!Is(text)) Fail($"Expected '{text}'.", Current); return Take(); }
    private bool Is(string text) => Current.Text == text;
    private JsToken Current => _tokens[Math.Min(_position, _tokens.Count - 1)];
    private JsToken Previous => _tokens[Math.Max(0, _position - 1)];
    private JsToken Take() { JsToken token = Current; Advance(); return token; }
    private void Advance() { if (_position < _tokens.Count - 1) _position++; }

    private void Fail(string message, JsToken token)
    {
        throw new LanguageSyntaxException(new(message, token.Line, token.Column));
    }

    private IReadOnlyList<JsToken> Lex(string source)
    {
        List<JsToken> tokens = []; int i = 0, line = 1, column = 1;
        while (i < source.Length)
        {
            char c = source[i];
            if (char.IsWhiteSpace(c)) { if (c == '\n') { line++; column = 1; } else column++; i++; continue; }
            if (c == '/' && i + 1 < source.Length && source[i + 1] == '/') { while (i < source.Length && source[i] != '\n') { i++; column++; } continue; }
            if (c == '/' && i + 1 < source.Length && source[i + 1] == '*') { int sl = line, sc = column; i += 2; column += 2; bool closed = false; while (i < source.Length) { if (source[i] == '*' && i + 1 < source.Length && source[i + 1] == '/') { i += 2; column += 2; closed = true; break; } if (source[i++] == '\n') { line++; column = 1; } else column++; } if (!closed) throw new LanguageSyntaxException(new("Unterminated comment.", sl, sc)); continue; }
            int start = i, tokenLine = line, tokenColumn = column;
            if (char.IsLetter(c) || c is '_' or '$') { i++; column++; while (i < source.Length && (char.IsLetterOrDigit(source[i]) || source[i] is '_' or '$')) { i++; column++; } tokens.Add(new(source[start..i], JsTokenKind.Identifier, tokenLine, tokenColumn)); continue; }
            if (char.IsDigit(c)) { i++; column++; while (i < source.Length && (char.IsLetterOrDigit(source[i]) || source[i] is '.' or '+' or '-') && !(source[i] is '+' or '-' && source[i - 1] is not 'e' and not 'E')) { i++; column++; } tokens.Add(new(source[start..i], JsTokenKind.Number, tokenLine, tokenColumn)); continue; }
            if (c is '\'' or '"') { char quote = c; i++; column++; bool closed = false; while (i < source.Length) { char value = source[i++]; column++; if (value == '\\' && i < source.Length) { i++; column++; continue; } if (value == quote) { closed = true; break; } if (value == '\n') { line++; column = 1; } } if (!closed) throw new LanguageSyntaxException(new("Unterminated string.", tokenLine, tokenColumn)); tokens.Add(new(source[start..i], JsTokenKind.String, tokenLine, tokenColumn)); continue; }
            string op = new(c, 1); if (i + 2 < source.Length && source.Substring(i, 3) is "===" or "!==") op = source.Substring(i, 3); else if (i + 1 < source.Length && source.Substring(i, 2) is "=>" or "==" or "!=" or "<=" or ">=" or "&&" or "||" or "+=" or "-=" or "++" or "--") op = source.Substring(i, 2);
            tokens.Add(new(op, JsTokenKind.Symbol, tokenLine, tokenColumn)); i += op.Length; column += op.Length;
        }
        tokens.Add(new("<end>", JsTokenKind.End, line, column)); return tokens;
    }
}
