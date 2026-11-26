namespace LuaCore;

public sealed class LuaLanguageCore : ILanguageCore
{
    private static readonly string[] Words = ["local", "function", "return", "if", "then", "elseif", "else", "end", "while", "do", "for", "break", "print", "and", "or", "not"];
    private static readonly SyntaxHighlightingRule[] Rules =
    [
        new(@"\b(local|function|return|if|then|elseif|else|end|while|do|for|break|and|or|not)\b", SyntaxTokenCategory.Keyword),
        new(@"\b[A-Za-z_][A-Za-z0-9_]*\s*(?=\()", SyntaxTokenCategory.Function),
        new(@"\b\d+(?:\.\d*)?(?:[eE][+-]?\d+)?", SyntaxTokenCategory.Number),
        new("(?:\"(?:\\\\.|[^\"\\\\])*\"|'(?:\\\\.|[^'\\\\])*')", SyntaxTokenCategory.String),
        new(@"--.*$", SyntaxTokenCategory.Comment)
    ];

    public string Id => "lua-procedural-c11";
    public string Name => "Lua (bounded procedural subset)";
    public IReadOnlyList<string> SourceExtensions => [".lua"];
    public IReadOnlyList<string> CompletionWords => Words;
    public IReadOnlyList<SyntaxHighlightingRule> HighlightingRules => Rules;

    public string GenerateC(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new LuaTranslator(source).Translate();
    }

    public string GetManualMarkdown()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("LuaCore.Manual.md")
            ?? throw new InvalidOperationException("The Lua language manual resource is missing.");
        using StreamReader reader = new(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}

internal enum LuaTokenKind { Identifier, Number, String, Symbol, Separator, End }
internal sealed record LuaToken(string Text, LuaTokenKind Kind, int Line, int Column);
internal sealed record LuaValue(string C, bool IsString = false);
internal abstract record LuaStatement;
internal sealed record LuaAssignment(string Name, string Value) : LuaStatement;
internal sealed record LuaPrint(LuaValue Value) : LuaStatement;
internal sealed record LuaIf(string Condition, IReadOnlyList<LuaStatement> Yes, IReadOnlyList<LuaStatement> No) : LuaStatement;
internal sealed record LuaWhile(string Condition, IReadOnlyList<LuaStatement> Body) : LuaStatement;
internal sealed record LuaFor(string Name, string Start, string Finish, string Step, IReadOnlyList<LuaStatement> Body) : LuaStatement;
internal sealed record LuaReturn(string? Value) : LuaStatement;
internal sealed record LuaBreak : LuaStatement;
internal sealed record LuaCallStatement(string Call) : LuaStatement;
internal sealed record LuaFunction(string Name, IReadOnlyList<string> Parameters, IReadOnlyList<LuaStatement> Body, IReadOnlyList<string> Variables);

internal sealed class LuaTranslator
{
    private static readonly IReadOnlyDictionary<string, (int Precedence, string C)> BinaryOperators = new Dictionary<string, (int, string)>(StringComparer.Ordinal)
    {
        ["or"] = (1, "||"), ["and"] = (2, "&&"), ["=="] = (3, "=="), ["~="] = (3, "!="), ["<"] = (3, "<"), [">"] = (3, ">"), ["<="] = (3, "<="), [">="] = (3, ">="),
        ["+"] = (4, "+"), ["-"] = (4, "-"), ["*"] = (5, "*"), ["/"] = (5, "/")
    };

    private readonly IReadOnlyList<LuaToken> _tokens;
    private readonly List<LuaFunction> _functions = [];
    private readonly List<(string Name, int Count, LuaToken Token)> _calls = [];
    private readonly HashSet<string> _variables = new(StringComparer.Ordinal);
    private HashSet<string> _currentVariables = null!;
    private int _position;
    private bool _inFunction;

    public LuaTranslator(string source) => _tokens = Lex(source);

    public string Translate()
    {
        _currentVariables = _variables;
        IReadOnlyList<LuaStatement> main = ParseBlock(topLevel: true);
        ExpectEnd();
        Dictionary<string, LuaFunction> functions = _functions.ToDictionary(function => function.Name, StringComparer.Ordinal);
        foreach ((string name, int count, LuaToken token) in _calls)
            if (!functions.TryGetValue(name, out LuaFunction? function)) Fail($"Call to undeclared Lua function '{name}'.", token);
            else if (count != function.Parameters.Count) Fail($"Function '{name}' expects {function.Parameters.Count} argument(s).", token);

        StringBuilder output = new();
        output.AppendLine("#include <stdio.h>");
        output.AppendLine();
        foreach (LuaFunction function in _functions)
            output.Append("static double lua_fn_").Append(function.Name).Append('(').Append(ParameterList(function.Parameters)).AppendLine(");");
        if (_functions.Count > 0) output.AppendLine();
        foreach (LuaFunction function in _functions)
        {
            output.Append("static double lua_fn_").Append(function.Name).Append('(').Append(ParameterList(function.Parameters)).AppendLine(")");
            output.AppendLine("{");
            foreach (string variable in function.Variables.Except(function.Parameters, StringComparer.Ordinal).Order(StringComparer.Ordinal))
                output.Append("    double lua_var_").Append(variable).AppendLine(" = 0.0;");
            Emit(output, function.Body, 1);
            if (function.Body.LastOrDefault() is not LuaReturn) output.AppendLine("    return 0.0;");
            output.AppendLine("}");
            output.AppendLine();
        }
        output.AppendLine("int main(void)");
        output.AppendLine("{");
        foreach (string variable in _variables.Order(StringComparer.Ordinal)) output.Append("    double lua_var_").Append(variable).AppendLine(" = 0.0;");
        Emit(output, main, 1);
        output.AppendLine("    return 0;");
        output.AppendLine("}");
        return output.ToString();
    }

    private IReadOnlyList<LuaStatement> ParseBlock(bool topLevel, params string[] terminators)
    {
        List<LuaStatement> statements = [];
        SkipSeparators();
        while (Current.Kind != LuaTokenKind.End && !terminators.Contains(Current.Text, StringComparer.Ordinal))
        {
            LuaToken start = Current;
            if (Current.Text == "function" || Current.Text == "local" && Peek(1).Text == "function")
            {
                if (!topLevel || _inFunction) Fail("Function declarations are supported only at the top level.", start);
                ParseFunction();
            }
            else statements.Add(ParseStatement());
            if (Current.Kind is not (LuaTokenKind.Separator or LuaTokenKind.End) && !terminators.Contains(Current.Text, StringComparer.Ordinal))
                Fail("Expected a newline or semicolon after the statement.", Current);
            SkipSeparators();
        }
        return statements;
    }

    private void ParseFunction()
    {
        if (Current.Text == "local") _position++;
        Expect("function");
        string name = ExpectKind(LuaTokenKind.Identifier, "Expected a function name.").Text;
        if (_functions.Any(function => function.Name == name)) Fail($"Duplicate function '{name}'.", Previous);
        Expect("(");
        List<string> parameters = [];
        if (!Match(")"))
        {
            do parameters.Add(ExpectKind(LuaTokenKind.Identifier, "Expected a parameter name.").Text);
            while (Match(","));
            Expect(")");
        }
        if (parameters.Distinct(StringComparer.Ordinal).Count() != parameters.Count) Fail("Duplicate function parameter.", Previous);
        SkipSeparators();
        HashSet<string> prior = _currentVariables;
        _currentVariables = new HashSet<string>(StringComparer.Ordinal);
        foreach (string parameter in parameters) _currentVariables.Add(parameter);
        _inFunction = true;
        IReadOnlyList<LuaStatement> body = ParseBlock(topLevel: false, "end");
        Expect("end");
        _inFunction = false;
        string[] variables = _currentVariables.Order(StringComparer.Ordinal).ToArray();
        _currentVariables = prior;
        _functions.Add(new(name, parameters, body, variables));
    }

    private LuaStatement ParseStatement()
    {
        if (Match("local"))
        {
            LuaToken name = ExpectKind(LuaTokenKind.Identifier, "Expected a local variable name.");
            Expect("=");
            LuaValue value = ParseExpression();
            RequireNumeric(value, name);
            _currentVariables.Add(name.Text);
            return new LuaAssignment(name.Text, value.C);
        }
        if (Current.Kind == LuaTokenKind.Identifier && Peek(1).Text == "=")
        {
            LuaToken name = Current; _position += 2;
            LuaValue value = ParseExpression(); RequireNumeric(value, name);
            _currentVariables.Add(name.Text);
            return new LuaAssignment(name.Text, value.C);
        }
        if (Match("print"))
        {
            LuaToken token = Previous;
            bool parenthesized = Match("(");
            LuaValue value = ParseExpression();
            if (parenthesized) Expect(")");
            return new LuaPrint(value);
        }
        if (Match("if"))
        {
            LuaValue condition = ParseExpression(); RequireNumeric(condition, Previous);
            Expect("then"); SkipSeparators();
            IReadOnlyList<LuaStatement> yes = ParseBlock(topLevel: false, "elseif", "else", "end");
            IReadOnlyList<LuaStatement> no = [];
            if (Match("elseif"))
            {
                LuaToken elseif = Previous;
                LuaValue test = ParseExpression(); RequireNumeric(test, elseif); Expect("then"); SkipSeparators();
                IReadOnlyList<LuaStatement> elseifBody = ParseBlock(topLevel: false, "elseif", "else", "end");
                no = [new LuaIf(test.C, elseifBody, ParseElseChain())];
            }
            else if (Match("else")) { SkipSeparators(); no = ParseBlock(topLevel: false, "end"); }
            Expect("end");
            return new LuaIf(condition.C, yes, no);
        }
        if (Match("while"))
        {
            LuaToken token = Previous;
            LuaValue condition = ParseExpression(); RequireNumeric(condition, token); Expect("do"); SkipSeparators();
            IReadOnlyList<LuaStatement> body = ParseBlock(topLevel: false, "end"); Expect("end");
            return new LuaWhile(condition.C, body);
        }
        if (Match("for"))
        {
            LuaToken name = ExpectKind(LuaTokenKind.Identifier, "Expected numeric-for variable."); Expect("=");
            LuaValue start = ParseExpression(); Expect(","); LuaValue finish = ParseExpression();
            LuaValue step = Match(",") ? ParseExpression() : new LuaValue("1.0");
            RequireNumeric(start, name); RequireNumeric(finish, name); RequireNumeric(step, name); Expect("do"); SkipSeparators();
            _currentVariables.Add(name.Text);
            IReadOnlyList<LuaStatement> body = ParseBlock(topLevel: false, "end"); Expect("end");
            return new LuaFor(name.Text, start.C, finish.C, step.C, body);
        }
        if (Match("return"))
        {
            if (!_inFunction) Fail("return is supported only inside a function.", Previous);
            if (Current.Kind is LuaTokenKind.Separator or LuaTokenKind.End || Current.Text is "end" or "else" or "elseif") return new LuaReturn(null);
            LuaValue value = ParseExpression(); RequireNumeric(value, Previous); return new LuaReturn(value.C);
        }
        if (Match("break")) return new LuaBreak();
        if (Current.Kind == LuaTokenKind.Identifier && Peek(1).Text == "(")
        {
            LuaValue call = ParseExpression();
            if (call.IsString) Fail("String expressions are not callable.", Previous);
            return new LuaCallStatement(call.C);
        }
        Fail($"Unsupported Lua statement '{Current.Text}'.", Current);
        throw new InvalidOperationException();
    }

    private IReadOnlyList<LuaStatement> ParseElseChain()
    {
        if (Match("elseif"))
        {
            LuaToken token = Previous; LuaValue test = ParseExpression(); RequireNumeric(test, token); Expect("then"); SkipSeparators();
            IReadOnlyList<LuaStatement> body = ParseBlock(topLevel: false, "elseif", "else", "end");
            IReadOnlyList<LuaStatement> next = ParseElseChain();
            return [new LuaIf(test.C, body, next)];
        }
        if (Match("else")) { SkipSeparators(); return ParseBlock(topLevel: false, "end"); }
        return [];
    }

    private LuaValue ParseExpression(int minimumPrecedence = 1)
    {
        LuaValue left;
        if (Match("not") || Match("-"))
        {
            string op = Previous.Text == "not" ? "!" : "-";
            LuaValue operand = ParseExpression(6); RequireNumeric(operand, Previous); left = new($"({op}{operand.C})");
        }
        else if (Match("(")) { left = ParseExpression(); Expect(")"); }
        else if (Current.Kind == LuaTokenKind.Number)
        {
            LuaToken number = Current; _position++; left = new(number.Text);
        }
        else if (Current.Kind == LuaTokenKind.String)
        {
            LuaToken str = Current; _position++; left = new(CQuote(Unescape(str.Text)), true);
        }
        else if (Current.Kind == LuaTokenKind.Identifier)
        {
            LuaToken identifier = Current; _position++;
            if (Match("("))
            {
                List<LuaValue> arguments = [];
                if (!Match(")"))
                {
                    do { LuaValue argument = ParseExpression(); RequireNumeric(argument, identifier); arguments.Add(argument); } while (Match(","));
                    Expect(")");
                }
                _calls.Add((identifier.Text, arguments.Count, identifier));
                left = new($"lua_fn_{identifier.Text}({string.Join(", ", arguments.Select(argument => argument.C))})");
            }
            else left = new("lua_var_" + identifier.Text);
        }
        else { Fail("Expected a Lua expression.", Current); throw new InvalidOperationException(); }

        while (BinaryOperators.TryGetValue(Current.Text, out (int Precedence, string C) op) && op.Precedence >= minimumPrecedence)
        {
            LuaToken token = Current; _position++;
            LuaValue right = ParseExpression(op.Precedence + 1);
            if (left.IsString || right.IsString) Fail("Strings are supported only as direct print arguments.", token);
            left = new($"({left.C} {op.C} {right.C})");
        }
        return left;
    }

    private void Emit(StringBuilder output, IReadOnlyList<LuaStatement> statements, int indent)
    {
        string pad = new(' ', indent * 4);
        foreach (LuaStatement statement in statements)
        {
            switch (statement)
            {
                case LuaAssignment assignment: output.Append(pad).Append("lua_var_").Append(assignment.Name).Append(" = ").Append(assignment.Value).AppendLine(";"); break;
                case LuaPrint print:
                    if (print.Value.IsString) output.Append(pad).Append("puts(").Append(print.Value.C).AppendLine(");");
                    else output.Append(pad).Append("printf(\"%.15g\\n\", (double)(").Append(print.Value.C).AppendLine("));");
                    break;
                case LuaIf conditional:
                    output.Append(pad).Append("if (").Append(conditional.Condition).AppendLine(")"); output.Append(pad).AppendLine("{"); Emit(output, conditional.Yes, indent + 1); output.Append(pad).AppendLine("}");
                    if (conditional.No.Count > 0) { output.Append(pad).AppendLine("else"); output.Append(pad).AppendLine("{"); Emit(output, conditional.No, indent + 1); output.Append(pad).AppendLine("}"); }
                    break;
                case LuaWhile loop: output.Append(pad).Append("while (").Append(loop.Condition).AppendLine(")"); output.Append(pad).AppendLine("{"); Emit(output, loop.Body, indent + 1); output.Append(pad).AppendLine("}"); break;
                case LuaFor loop: output.Append(pad).Append("for (lua_var_").Append(loop.Name).Append(" = ").Append(loop.Start).Append("; ").Append(loop.Step).Append(" >= 0 ? lua_var_").Append(loop.Name).Append(" <= ").Append(loop.Finish).Append(" : lua_var_").Append(loop.Name).Append(" >= ").Append(loop.Finish).Append("; lua_var_").Append(loop.Name).Append(" += ").Append(loop.Step).AppendLine(")"); output.Append(pad).AppendLine("{"); Emit(output, loop.Body, indent + 1); output.Append(pad).AppendLine("}"); break;
                case LuaReturn ret: output.Append(pad).Append("return ").Append(ret.Value ?? "0.0").AppendLine(";"); break;
                case LuaBreak: output.Append(pad).AppendLine("break;"); break;
                case LuaCallStatement call: output.Append(pad).Append(call.Call).AppendLine(";"); break;
            }
        }
    }

    private static IReadOnlyList<LuaToken> Lex(string source)
    {
        List<LuaToken> tokens = []; int line = 1, column = 1;
        for (int i = 0; i < source.Length;)
        {
            char ch = source[i];
            if (ch is ' ' or '\t' or '\r') { i++; column++; continue; }
            if (ch == '\n' || ch == ';') { tokens.Add(new(ch.ToString(), LuaTokenKind.Separator, line, column)); if (ch == '\n') { line++; column = 1; } else column++; i++; continue; }
            if (ch == '-' && i + 1 < source.Length && source[i + 1] == '-') { while (i < source.Length && source[i] != '\n') { i++; column++; } continue; }
            int start = i, startColumn = column;
            if (char.IsLetter(ch) || ch == '_')
            {
                i++; column++; while (i < source.Length && (char.IsLetterOrDigit(source[i]) || source[i] == '_')) { i++; column++; }
                string text = source[start..i]; tokens.Add(new(text, text is "and" or "or" or "not" ? LuaTokenKind.Symbol : LuaTokenKind.Identifier, line, startColumn)); continue;
            }
            if (char.IsDigit(ch) || ch == '.' && i + 1 < source.Length && char.IsDigit(source[i + 1]))
            {
                Match match = Regex.Match(source[i..], @"^(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?");
                string text = match.Value; tokens.Add(new(text, LuaTokenKind.Number, line, startColumn)); i += text.Length; column += text.Length; continue;
            }
            if (ch is '\'' or '"')
            {
                char quote = ch; i++; column++; StringBuilder value = new(); bool closed = false;
                while (i < source.Length)
                {
                    ch = source[i++]; column++;
                    if (ch == quote) { closed = true; break; }
                    if (ch == '\\' && i < source.Length) { value.Append(ch).Append(source[i++]); column++; }
                    else { if (ch == '\n') Fail("Newline in a quoted Lua string.", new("", LuaTokenKind.String, line, startColumn)); value.Append(ch); }
                }
                if (!closed) Fail("Unterminated Lua string.", new("", LuaTokenKind.String, line, startColumn));
                tokens.Add(new(quote + value.ToString() + quote, LuaTokenKind.String, line, startColumn)); continue;
            }
            string symbol = i + 1 < source.Length && source.Substring(i, 2) is "==" or "~=" or "<=" or ">="
                ? source.Substring(i, 2) : ch.ToString();
            if ("+-*/=<>(),".Contains(ch) == false && symbol.Length == 1) Fail($"Unsupported Lua character '{ch}'.", new(ch.ToString(), LuaTokenKind.Symbol, line, column));
            tokens.Add(new(symbol, LuaTokenKind.Symbol, line, startColumn)); i += symbol.Length; column += symbol.Length;
        }
        tokens.Add(new("<end>", LuaTokenKind.End, line, column)); return tokens;
    }

    private static string Unescape(string token) => Regex.Unescape(token[1..^1]);
    private static string CQuote(string text) => "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "\\r", StringComparison.Ordinal).Replace("\t", "\\t", StringComparison.Ordinal) + "\"";
    private static string ParameterList(IReadOnlyList<string> parameters) => parameters.Count == 0 ? "void" : string.Join(", ", parameters.Select(name => "double lua_var_" + name));
    private static void RequireNumeric(LuaValue value, LuaToken token) { if (value.IsString) Fail("Strings are supported only as direct print arguments.", token); }
    private static void Fail(string message, LuaToken token) => throw new LanguageSyntaxException(new(message, token.Line, token.Column));
    private LuaToken Current => _tokens[_position];
    private LuaToken Previous => _tokens[Math.Max(0, _position - 1)];
    private LuaToken Peek(int offset) => _tokens[Math.Min(_position + offset, _tokens.Count - 1)];
    private bool Match(string text) { if (Current.Text != text) return false; _position++; return true; }
    private void Expect(string text) { if (!Match(text)) Fail($"Expected '{text}'.", Current); }
    private LuaToken ExpectKind(LuaTokenKind kind, string message) { if (Current.Kind != kind) Fail(message, Current); return _tokens[_position++]; }
    private void SkipSeparators() { while (Current.Kind == LuaTokenKind.Separator) _position++; }
    private void ExpectEnd() { if (Current.Kind != LuaTokenKind.End) Fail($"Unexpected token '{Current.Text}'.", Current); }
}
