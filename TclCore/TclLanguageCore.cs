namespace TclCore;

public sealed class TclLanguageCore : ILanguageCore
{
    private static readonly string[] Words = ["set", "puts", "gets", "expr", "if", "elseif", "else", "while", "for", "foreach", "proc", "return", "break", "continue", "string"];
    private static readonly SyntaxHighlightingRule[] Rules =
    [
        new(@"\b(set|puts|gets|expr|if|elseif|else|while|for|foreach|proc|return|break|continue|string)\b", SyntaxTokenCategory.Keyword),
        new(@"\b[A-Za-z_][A-Za-z0-9_]*\s*(?=\[)", SyntaxTokenCategory.Function),
        new(@"\b\d+(?:\.\d*)?(?:[eE][+-]?\d+)?", SyntaxTokenCategory.Number),
        new("\"(?:\\\\.|[^\"\\\\])*\"", SyntaxTokenCategory.String),
        new(@"#.*$", SyntaxTokenCategory.Comment)
    ];

    public string Id => "tcl-procedural-c11";
    public string Name => "Tcl (bounded procedural string subset)";
    public IReadOnlyList<string> SourceExtensions => [".tcl"];
    public IReadOnlyList<string> CompletionWords => Words;
    public IReadOnlyList<SyntaxHighlightingRule> HighlightingRules => Rules;

    public string GenerateC(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new TclCommandTranslator(source).Translate();
    }

    public string GetManualMarkdown()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("TclCore.Manual.md")
            ?? throw new InvalidOperationException("The Tcl language manual resource is missing.");
        using StreamReader reader = new(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}

internal enum TclTokenKind { Word, Number, String, Variable, Group, Bracket, Separator, End }
internal sealed record TclToken(string Text, TclTokenKind Kind, int Line, int Column);
internal abstract record TclStatement;
internal sealed record TclSet(string Name, string Value, TclValueKind Kind) : TclStatement;
internal sealed record TclPuts(string Value, TclValueKind Kind) : TclStatement;
internal sealed record TclIf(string Condition, IReadOnlyList<TclStatement> Yes, IReadOnlyList<TclStatement> No) : TclStatement;
internal sealed record TclWhile(string Condition, IReadOnlyList<TclStatement> Body) : TclStatement;
internal sealed record TclReturn(string? Value) : TclStatement;
internal sealed record TclFlow(string Keyword) : TclStatement;
internal sealed record TclCall(string Name, IReadOnlyList<string> Arguments) : TclStatement;
internal sealed record TclProcedure(string Name, IReadOnlyList<string> Parameters, IReadOnlyList<TclStatement> Body);
internal enum TclValueKind { Number, Variable, String, Expression, Call }
internal sealed record TclProgram(IReadOnlyList<TclStatement> Statements, IReadOnlyList<TclProcedure> Procedures);

internal sealed class TclTranslator
{
    private readonly string _source;
    private readonly List<TclProcedure> _procedures = [];
    private readonly HashSet<string> _procedureNames = new(StringComparer.Ordinal);

    public TclTranslator(string source) => _source = source;

    public string Translate()
    {
        TclProgram program = ParseScript(_source, topLevel: true);
        foreach (TclProcedure procedure in _procedures)
            ValidateCalls(procedure.Body, procedure.Name);
        ValidateCalls(program.Statements, null);
        StringBuilder result = new();
        result.AppendLine("void rb_console_write_text(const char *text);");
        result.AppendLine("void rb_console_write_number(double value);");
        result.AppendLine("void rb_console_newline(void);");
        result.AppendLine();
        foreach (TclProcedure procedure in _procedures)
            result.Append("double tcl_proc_").Append(procedure.Name).Append('(').Append(ParameterList(procedure.Parameters)).AppendLine(");");
        if (_procedures.Count > 0) result.AppendLine();
        foreach (TclProcedure procedure in _procedures)
        {
            result.Append("double tcl_proc_").Append(procedure.Name).Append('(').Append(ParameterList(procedure.Parameters)).AppendLine(")");
            result.AppendLine("{");
            HashSet<string> variables = CollectVariables(procedure.Body);
            foreach (string variable in variables.Except(procedure.Parameters, StringComparer.Ordinal).Order(StringComparer.Ordinal))
                result.Append("    double tcl_var_").Append(variable).AppendLine(" = 0.0;");
            EmitStatements(result, procedure.Body, 1);
            result.AppendLine("    return 0.0;");
            result.AppendLine("}"); result.AppendLine();
        }
        result.AppendLine("int main(void)"); result.AppendLine("{");
        foreach (string variable in CollectVariables(program.Statements).Order(StringComparer.Ordinal))
            result.Append("    double tcl_var_").Append(variable).AppendLine(" = 0.0;");
        EmitStatements(result, program.Statements, 1);
        result.AppendLine("    return 0;"); result.AppendLine("}");
        return result.ToString();
    }

    private TclProgram ParseScript(string script, bool topLevel)
    {
        List<TclToken> tokens = Lex(script);
        int position = 0;
        List<TclStatement> statements = [];
        while (tokens[position].Kind != TclTokenKind.End)
        {
            while (tokens[position].Kind == TclTokenKind.Separator) position++;
            if (tokens[position].Kind == TclTokenKind.End) break;
            TclToken command = tokens[position++];
            if (command.Kind != TclTokenKind.Word) Fail("Expected a Tcl command name.", command);
            List<TclToken> args = [];
            while (tokens[position].Kind is not (TclTokenKind.Separator or TclTokenKind.End)) args.Add(tokens[position++]);
            if (command.Text == "proc")
            {
                if (!topLevel) Fail("Procedures must be declared at top level; nested procedures/closures are not supported.", command);
                RequireCount(args, 3, command, "proc name {parameters} {body}");
                string name = SimpleName(args[0], "Expected procedure name.");
                if (!_procedureNames.Add(name)) Fail($"Duplicate procedure '{name}'.", args[0]);
                if (args[1].Kind != TclTokenKind.Group || args[2].Kind != TclTokenKind.Group) Fail("proc parameters and body must be braced.", args[1]);
                List<string> parameters = Lex(args[1].Text).Where(t => t.Kind != TclTokenKind.End).Select(t => SimpleName(t, "Expected parameter name.")).ToList();
                if (parameters.Distinct(StringComparer.Ordinal).Count() != parameters.Count) Fail("Duplicate procedure parameter.", args[1]);
                int procedureIndex = _procedures.Count;
                _procedures.Add(new(name, parameters, []));
                TclProgram body = ParseScript(args[2].Text, topLevel: false);
                _procedures[procedureIndex] = new(name, parameters, body.Statements);
                continue;
            }
            statements.Add(ParseCommand(command, args, topLevel));
        }
        return new(statements, _procedures);
    }

    private TclStatement ParseCommand(TclToken command, IReadOnlyList<TclToken> args, bool topLevel)
    {
        switch (command.Text)
        {
            case "set":
                RequireCount(args, 2, command, "set name value");
                string name = SimpleName(args[0], "Expected variable name.");
                (string value, TclValueKind kind) = ParseValue(args[1]);
                return new TclSet(name, value, kind);
            case "puts":
                RequireCount(args, 1, command, "puts value");
                (string output, TclValueKind outputKind) = ParseValue(args[0]);
                return new TclPuts(output, outputKind);
            case "if":
                if (args.Count is < 2 or > 4 || args[0].Kind != TclTokenKind.Group || args[1].Kind != TclTokenKind.Group)
                    Fail("Expected if {condition} {body} with optional else {body}.", command);
                IReadOnlyList<TclStatement> no = [];
                if (args.Count > 2)
                {
                    if (args.Count != 4 || args[2].Text != "else" || args[3].Kind != TclTokenKind.Group) Fail("Expected else {body}.", args[2]);
                    no = ParseScript(args[3].Text, topLevel: false).Statements;
                }
                return new TclIf(RenderExpression(args[0].Text, args[0]), ParseScript(args[1].Text, topLevel: false).Statements, no);
            case "while":
                RequireCount(args, 2, command, "while {condition} {body}");
                if (args[0].Kind != TclTokenKind.Group || args[1].Kind != TclTokenKind.Group) Fail("while condition and body must be braced.", command);
                return new TclWhile(RenderExpression(args[0].Text, args[0]), ParseScript(args[1].Text, topLevel: false).Statements);
            case "return":
                if (args.Count > 1) Fail("return accepts at most one numeric value.", command);
                return new TclReturn(args.Count == 0 ? null : RenderValue(ParseValue(args[0]), args[0]));
            case "break": case "continue":
                RequireCount(args, 0, command, command.Text);
                return new TclFlow(command.Text);
            case "expr":
                Fail("expr is an expression command and must appear in brackets, for example [expr {$x + 1}].", command);
                break;
        }
        if (_procedureNames.Contains(command.Text) || topLevel && command.Text.Length > 0)
        {
            if (args.Any(arg => arg.Kind is TclTokenKind.Group or TclTokenKind.String or TclTokenKind.Bracket)) Fail("Procedure-call arguments must be simple numeric values or variables.", command);
            return new TclCall(command.Text, args.Select(arg => RenderValue(ParseValue(arg), arg)).ToArray());
        }
        Fail($"Unsupported Tcl command '{command.Text}'.", command);
        throw new InvalidOperationException();
    }

    private (string Value, TclValueKind Kind) ParseValue(TclToken token)
    {
        return token.Kind switch
        {
            TclTokenKind.Number => (token.Text, TclValueKind.Number),
            TclTokenKind.Variable => (Sanitize(token.Text), TclValueKind.Variable),
            TclTokenKind.String => (token.Text, TclValueKind.String),
            TclTokenKind.Bracket => ParseBracket(token),
            _ => throw Diagnostic("Only numeric literals, variables, quoted puts strings, [expr {...}], and procedure results are supported as values.", token)
        };
    }

    private (string Value, TclValueKind Kind) ParseBracket(TclToken token)
    {
        string content = token.Text.Trim();
        Match expression = Regex.Match(content, "^expr\\s*\\{(.*)\\}$", RegexOptions.Singleline);
        if (expression.Success) return (RenderExpression(expression.Groups[1].Value, token), TclValueKind.Expression);
        Match call = Regex.Match(content, "^([A-Za-z_][A-Za-z0-9_]*)(?:\\s+(.*))?$", RegexOptions.Singleline);
        if (call.Success && _procedureNames.Contains(call.Groups[1].Value))
        {
            string[] arguments = call.Groups[2].Success ? call.Groups[2].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries) : [];
            TclProcedure procedure = _procedures.First(item => item.Name == call.Groups[1].Value);
            if (arguments.Length != procedure.Parameters.Count) throw Diagnostic($"Procedure '{procedure.Name}' expects {procedure.Parameters.Count} argument(s).", token);
            return ($"tcl_proc_{call.Groups[1].Value}({string.Join(", ", arguments.Select(argument => RenderExpression(argument, token)))} )", TclValueKind.Call);
        }
        throw Diagnostic("Only [expr {...}] or a direct [procedure arg ...] substitution is supported.", token);
    }

    private string RenderValue((string Value, TclValueKind Kind) value, TclToken token) => value.Kind switch
    {
        TclValueKind.Number => value.Value,
        TclValueKind.Variable => "tcl_var_" + value.Value,
        TclValueKind.Expression or TclValueKind.Call => value.Value,
        _ => throw Diagnostic("Strings are supported only as direct puts arguments.", token)
    };

    private string RenderExpression(string expression, TclToken origin)
    {
        string text = Regex.Replace(expression, @"\$([A-Za-z_][A-Za-z0-9_]*)", match => "tcl_var_" + match.Groups[1].Value);
        text = Regex.Replace(text, @"\beq\b", "==", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"\bne\b", "!=", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"\band\b", "&&", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"\bor\b", "||", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"\bnot\b", "!", RegexOptions.IgnoreCase);
        if (!Regex.IsMatch(text, @"^[A-Za-z0-9_+\-*/%().<>=!&| \t]+$")) throw Diagnostic("Unsupported Tcl expression syntax.", origin);
        return text;
    }

    private void EmitStatements(StringBuilder output, IReadOnlyList<TclStatement> statements, int indent)
    {
        string pad = new(' ', indent * 4);
        foreach (TclStatement statement in statements)
        {
            switch (statement)
            {
                case TclSet set: output.Append(pad).Append("tcl_var_").Append(set.Name).Append(" = ").Append(RenderValue((set.Value, set.Kind), new("", TclTokenKind.Word, 1, 1))).AppendLine(";"); break;
                case TclPuts puts:
                    if (puts.Kind == TclValueKind.String) output.Append(pad).Append("rb_console_write_text(").Append(CString(puts.Value)).AppendLine(");");
                    else output.Append(pad).Append("rb_console_write_number(").Append(RenderValue((puts.Value, puts.Kind), new("", TclTokenKind.Word, 1, 1))).AppendLine(");");
                    output.Append(pad).AppendLine("rb_console_newline();"); break;
                case TclIf conditional:
                    output.Append(pad).Append("if (").Append(conditional.Condition).AppendLine(")"); output.Append(pad).AppendLine("{"); EmitStatements(output, conditional.Yes, indent + 1); output.Append(pad).AppendLine("}");
                    if (conditional.No.Count > 0) { output.Append(pad).AppendLine("else"); output.Append(pad).AppendLine("{"); EmitStatements(output, conditional.No, indent + 1); output.Append(pad).AppendLine("}"); } break;
                case TclWhile loop: output.Append(pad).Append("while (").Append(loop.Condition).AppendLine(")"); output.Append(pad).AppendLine("{"); EmitStatements(output, loop.Body, indent + 1); output.Append(pad).AppendLine("}"); break;
                case TclReturn ret: output.Append(pad).Append("return ").Append(ret.Value ?? "0.0").AppendLine(";"); break;
                case TclFlow flow: output.Append(pad).Append(flow.Keyword).AppendLine(";"); break;
                case TclCall call: output.Append(pad).Append("tcl_proc_").Append(call.Name).Append('(').Append(string.Join(", ", call.Arguments)).AppendLine(");"); break;
            }
        }
    }

    private void ValidateCalls(IEnumerable<TclStatement> statements, string? procedure)
    {
        foreach (TclStatement statement in statements)
        {
            if (statement is TclCall call && !_procedures.Any(p => p.Name == call.Name)) throw new LanguageSyntaxException(new($"Unknown procedure '{call.Name}'.", 1, 1));
            if (statement is TclIf conditional) { ValidateCalls(conditional.Yes, procedure); ValidateCalls(conditional.No, procedure); }
            if (statement is TclWhile loop) ValidateCalls(loop.Body, procedure);
        }
    }

    private HashSet<string> CollectVariables(IEnumerable<TclStatement> statements)
    {
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (TclStatement statement in statements)
        {
            if (statement is TclSet set) names.Add(set.Name);
            if (statement is TclIf conditional) { names.UnionWith(CollectVariables(conditional.Yes)); names.UnionWith(CollectVariables(conditional.No)); }
            if (statement is TclWhile loop) names.UnionWith(CollectVariables(loop.Body));
        }
        return names;
    }

    private string ParameterList(IReadOnlyList<string> parameters) => parameters.Count == 0 ? "void" : string.Join(", ", parameters.Select(name => "double tcl_var_" + name));
    private static string Sanitize(string value) => value.TrimStart('$');
    private static string CString(string value) => "\"" + value[1..^1].Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
    private string SimpleName(TclToken token, string message) { if (token.Kind != TclTokenKind.Word || !Regex.IsMatch(token.Text, @"^[A-Za-z_][A-Za-z0-9_]*$")) throw Diagnostic(message, token); return token.Text; }
    private void RequireCount(IReadOnlyList<TclToken> args, int count, TclToken command, string form) { if (args.Count != count) throw Diagnostic($"Expected {form}.", command); }
    private LanguageSyntaxException Diagnostic(string message, TclToken token) => new(new(message, token.Line, token.Column));
    private void Fail(string message, TclToken token) => throw Diagnostic(message, token);

    private static List<TclToken> Lex(string source)
    {
        List<TclToken> tokens = []; int i = 0, line = 1, column = 1;
        while (i < source.Length)
        {
            char c = source[i];
            if (c is '\r' or '\n' or ';') { int sl = line, sc = column; if (c == '\r' && i + 1 < source.Length && source[i + 1] == '\n') i++; i++; if (c is '\r' or '\n') { line++; column = 1; } else column++; tokens.Add(new(";", TclTokenKind.Separator, sl, sc)); continue; }
            if (char.IsWhiteSpace(c)) { i++; column++; continue; }
            if (c == '#') { while (i < source.Length && source[i] is not ('\r' or '\n')) { i++; column++; } continue; }
            int start = i, tokenLine = line, tokenColumn = column;
            if (c == '{' || c == '[')
            {
                char open = c, close = c == '{' ? '}' : ']'; int depth = 1; i++; column++;
                while (i < source.Length && depth > 0) { char value = source[i++]; if (value == open) depth++; else if (value == close) depth--; if (value == '\n') { line++; column = 1; } else column++; }
                if (depth != 0) throw new LanguageSyntaxException(new($"Unterminated '{open}' group.", tokenLine, tokenColumn));
                tokens.Add(new(source[(start + 1)..(i - 1)], open == '{' ? TclTokenKind.Group : TclTokenKind.Bracket, tokenLine, tokenColumn)); continue;
            }
            if (c == '"') { i++; column++; bool closed = false; while (i < source.Length) { char value = source[i++]; column++; if (value == '\\' && i < source.Length) { i++; column++; continue; } if (value == '"') { closed = true; break; } if (value == '\n') { line++; column = 1; } } if (!closed) throw new LanguageSyntaxException(new("Unterminated quoted string.", tokenLine, tokenColumn)); tokens.Add(new(source[start..i], TclTokenKind.String, tokenLine, tokenColumn)); continue; }
            if (c == '$') { i++; column++; while (i < source.Length && (char.IsLetterOrDigit(source[i]) || source[i] == '_')) { i++; column++; } if (i == start + 1) throw new LanguageSyntaxException(new("Expected variable name after '$'.", tokenLine, tokenColumn)); tokens.Add(new(source[(start + 1)..i], TclTokenKind.Variable, tokenLine, tokenColumn)); continue; }
            while (i < source.Length && !char.IsWhiteSpace(source[i]) && source[i] is not ';' and not '{' and not '[') { i++; column++; }
            string word = source[start..i]; TclTokenKind kind = double.TryParse(word, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _) ? TclTokenKind.Number : TclTokenKind.Word;
            tokens.Add(new(word, kind, tokenLine, tokenColumn));
        }
        tokens.Add(new("<end>", TclTokenKind.End, line, column)); return tokens;
    }
}
