namespace RexxCore;

public sealed class RexxLanguageCore : ILanguageCore
{
    private static readonly string[] Words = ["say", "if", "then", "else", "do", "end", "while", "to", "by", "exit", "return"];
    private static readonly SyntaxHighlightingRule[] Rules =
    [
        new(@"\b(SAY|IF|THEN|ELSE|DO|END|WHILE|TO|BY|EXIT|RETURN)\b", SyntaxTokenCategory.Keyword),
        new(@"\b\d+(?:\.\d*)?(?:[eE][+-]?\d+)?", SyntaxTokenCategory.Number),
        new("(?:\"(?:\"\"|[^\"])*\"|'(?:''|[^'])*')", SyntaxTokenCategory.String),
        new(@"/\*.*?\*/", SyntaxTokenCategory.Comment)
    ];

    public string Id => "rexx-procedural-c11";
    public string Name => "Rexx (bounded procedural subset)";
    public IReadOnlyList<string> SourceExtensions => [".rexx", ".rex", ".rx"];
    public IReadOnlyList<string> CompletionWords => Words;
    public IReadOnlyList<SyntaxHighlightingRule> HighlightingRules => Rules;

    public string GenerateC(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new RexxTranslator(source).Translate();
    }

    public string GetManualMarkdown()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("RexxCore.Manual.md")
            ?? throw new InvalidOperationException("The Rexx language manual resource is missing.");
        using StreamReader reader = new(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}

internal abstract record RexxStatement;
internal sealed record RexxSay(IReadOnlyList<(string Text, bool IsString, bool IsVariable, bool IsNumber)> Parts) : RexxStatement;
internal sealed record RexxAssign(string Name, string Value, bool IsString, bool IsVariable) : RexxStatement;
internal sealed record RexxIf(string Condition, IReadOnlyList<RexxStatement> Yes, IReadOnlyList<RexxStatement> No) : RexxStatement;
internal sealed record RexxWhile(string Condition, IReadOnlyList<RexxStatement> Body) : RexxStatement;
internal sealed record RexxDo(string? Name, string? Start, string? Finish, string? Step, string? Condition, IReadOnlyList<RexxStatement> Body) : RexxStatement;
internal sealed record RexxExit(string? Value) : RexxStatement;
internal sealed record RexxRawBlock(IReadOnlyList<RexxStatement> Body) : RexxStatement;

internal sealed class RexxTranslator
{
    private readonly string[] _lines;
    private readonly HashSet<string> _variables = new(StringComparer.Ordinal);
    private int _line;

    public RexxTranslator(string source) => _lines = RemoveComments(source).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');

    public string Translate()
    {
        IReadOnlyList<RexxStatement> statements = ParseBlock(expectEnd: false);
        StringBuilder output = new();
        output.AppendLine("#include <stdio.h>");
        output.AppendLine("#include <stdlib.h>");
        output.AppendLine("#include <string.h>");
        output.AppendLine();
        output.AppendLine("int main(void)");
        output.AppendLine("{");
        foreach (string variable in _variables.Order(StringComparer.Ordinal))
            output.Append("    char rx_var_").Append(variable).Append("[256] = ").Append(CQuote(variable)).AppendLine(";");
        Emit(output, statements, 1);
        if (statements.LastOrDefault() is not RexxExit) output.AppendLine("    return 0;");
        output.AppendLine("}");
        return output.ToString();
    }

    private IReadOnlyList<RexxStatement> ParseBlock(bool expectEnd, params string[] terminators)
    {
        List<RexxStatement> statements = [];
        while (_line < _lines.Length)
        {
            string text = _lines[_line].Trim();
            if (text.Length == 0) { _line++; continue; }
            if (text.Equals("END", StringComparison.OrdinalIgnoreCase))
            {
                if (!expectEnd) Fail("END has no matching DO block.", _line + 1);
                _line++; return statements;
            }
            if (terminators.Any(term => text.StartsWith(term, StringComparison.OrdinalIgnoreCase))) return statements;
            int currentLine = _line + 1;
            if (Regex.IsMatch(text, @"^DO\s+[A-Za-z_][A-Za-z0-9_]*\s*=", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                Match loop = Regex.Match(text, @"^DO\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*(?<start>.+?)\s+TO\s+(?<end>.+?)(?:\s+BY\s+(?<step>.+))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (!loop.Success) Fail("Expected DO variable = start TO end [BY step].", currentLine);
                string name = Normalize(loop.Groups["name"].Value); _variables.Add(name);
                string start = NumericExpression(loop.Groups["start"].Value, currentLine);
                string finish = NumericExpression(loop.Groups["end"].Value, currentLine);
                string step = loop.Groups["step"].Success ? NumericExpression(loop.Groups["step"].Value, currentLine) : "1.0";
                _line++; IReadOnlyList<RexxStatement> body = ParseBlock(expectEnd: true);
                statements.Add(new RexxDo(name, start, finish, step, null, body)); continue;
            }
            if (Regex.IsMatch(text, @"^DO\s+WHILE\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                string condition = text[(text.IndexOf("WHILE", StringComparison.OrdinalIgnoreCase) + 5)..].Trim();
                condition = NumericExpression(condition, currentLine);
                _line++; IReadOnlyList<RexxStatement> body = ParseBlock(expectEnd: true);
                statements.Add(new RexxWhile(condition, body)); continue;
            }
            if (text.Equals("DO", StringComparison.OrdinalIgnoreCase))
            {
                _line++; statements.Add(new RexxRawBlock(ParseBlock(expectEnd: true))); continue;
            }
            Match conditional = Regex.Match(text, @"^IF\s+(?<condition>.+?)\s+THEN\s+(?<body>.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (conditional.Success)
            {
                string condition = NumericExpression(conditional.Groups["condition"].Value, currentLine);
                string bodyText = conditional.Groups["body"].Value.Trim();
                _line++;
                IReadOnlyList<RexxStatement> yes = bodyText.Equals("DO", StringComparison.OrdinalIgnoreCase)
                    ? ParseBlock(expectEnd: true)
                    : [ParseSimple(bodyText, currentLine)];
                IReadOnlyList<RexxStatement> no = [];
                if (_line < _lines.Length)
                {
                    string elseLine = _lines[_line].Trim();
                    Match elseMatch = Regex.Match(elseLine, @"^ELSE(?:\s+(?<body>.*))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                    if (elseMatch.Success)
                    {
                        string elseBody = elseMatch.Groups["body"].Value.Trim(); _line++;
                        if (elseBody.Equals("DO", StringComparison.OrdinalIgnoreCase)) no = ParseBlock(expectEnd: true);
                        else if (elseBody.Length > 0) no = [ParseSimple(elseBody, _line)];
                        else if (_line < _lines.Length && _lines[_line].Trim().Equals("DO", StringComparison.OrdinalIgnoreCase)) { _line++; no = ParseBlock(expectEnd: true); }
                        else Fail("ELSE must be followed by a statement or DO block.", _line + 1);
                    }
                }
                statements.Add(new RexxIf(condition, yes, no)); continue;
            }
            statements.Add(ParseSimple(text, currentLine));
            _line++;
        }
        if (expectEnd) Fail("DO block is missing END.", _lines.Length);
        return statements;
    }

    private RexxStatement ParseSimple(string text, int line)
    {
        if (text.StartsWith("SAY", StringComparison.OrdinalIgnoreCase) && (text.Length == 3 || char.IsWhiteSpace(text[3])))
        {
            string rest = text.Length == 3 ? string.Empty : text[3..].Trim();
            return new RexxSay(ParseSayParts(rest, line));
        }
        if (text.StartsWith("EXIT", StringComparison.OrdinalIgnoreCase) && (text.Length == 4 || char.IsWhiteSpace(text[4])))
        {
            string value = text.Length == 4 ? string.Empty : text[4..].Trim();
            return new RexxExit(value.Length == 0 ? null : NumericExpression(value, line));
        }
        Match assignment = Regex.Match(text, @"^(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*(?<value>.+)$", RegexOptions.CultureInvariant);
        if (assignment.Success)
        {
            string name = Normalize(assignment.Groups["name"].Value); string value = assignment.Groups["value"].Value.Trim(); _variables.Add(name);
            if (IsQuoted(value)) return new RexxAssign(name, CQuote(Unquote(value)), true, false);
            if (Regex.IsMatch(value, @"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant))
            {
                string variable = Normalize(value); _variables.Add(variable); return new RexxAssign(name, variable, false, true);
            }
            return new RexxAssign(name, NumericExpression(value, line), false, false);
        }
        Fail($"Unsupported Rexx statement '{text}'.", line);
        throw new InvalidOperationException();
    }

    private IReadOnlyList<(string Text, bool IsString, bool IsVariable, bool IsNumber)> ParseSayParts(string text, int line)
    {
        List<(string, bool, bool, bool)> parts = [];
        for (int position = 0; position < text.Length;)
        {
            while (position < text.Length && char.IsWhiteSpace(text[position])) position++;
            if (position == text.Length) break;
            if (text[position] is '\'' or '"')
            {
                char quote = text[position]; int start = position++;
                while (position < text.Length)
                {
                    if (text[position] == quote)
                    {
                        if (position + 1 < text.Length && text[position + 1] == quote) { position += 2; continue; }
                        position++; break;
                    }
                    position++;
                }
                string literal = text[start..position];
                if (literal.Length < 2 || literal[^1] != quote) Fail("Unterminated Rexx string literal.", line);
                parts.Add((CQuote(Unquote(literal)), true, false, false)); continue;
            }
            int wordStart = position;
            while (position < text.Length && !char.IsWhiteSpace(text[position])) position++;
            string word = text[wordStart..position];
            if (Regex.IsMatch(word, @"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant))
            {
                string name = Normalize(word); _variables.Add(name); parts.Add((name, false, true, false));
            }
            else if (Regex.IsMatch(word, @"^(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?$", RegexOptions.CultureInvariant)) parts.Add((word, false, false, true));
            else Fail($"Unsupported SAY item '{word}'.", line);
        }
        return parts;
    }

    private string NumericExpression(string expression, int line)
    {
        List<string> pieces = [];
        int position = 0;
        while (position < expression.Length)
        {
            if (char.IsWhiteSpace(expression[position])) { position++; continue; }
            Match token = Regex.Match(expression[position..], @"^(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?|^[A-Za-z_][A-Za-z0-9_]*|^(?:<=|>=|<>|\\=|==|[()+*/<>=-])|^\+");
            if (!token.Success) Fail($"Unsupported numeric expression near '{expression[position..]}'.", line);
            string text = token.Value; position += text.Length;
            if (Regex.IsMatch(text, @"^[A-Za-z_]", RegexOptions.CultureInvariant))
            {
                string name = Normalize(text); _variables.Add(name); pieces.Add($"strtod(rx_var_{name}, NULL)");
            }
            else if (text is "=" or "==") pieces.Add("==");
            else if (text is "\\=" or "<>") pieces.Add("!=");
            else pieces.Add(text);
        }
        if (pieces.Count == 0) Fail("Expected a numeric expression.", line);
        string result = string.Join(" ", pieces);
        if (!Regex.IsMatch(result, @"^[A-Za-z0-9_(),. +*/<>=!-]+$", RegexOptions.CultureInvariant)) Fail("Invalid numeric expression.", line);
        return result;
    }

    private void Emit(StringBuilder output, IReadOnlyList<RexxStatement> statements, int indent)
    {
        string pad = new(' ', indent * 4);
        foreach (RexxStatement statement in statements)
        {
            switch (statement)
            {
                case RexxSay say:
                    bool firstPart = true;
                    foreach ((string text, bool isString, bool isVariable, bool isNumber) in say.Parts)
                    {
                        if (!firstPart) output.Append(pad).AppendLine("fputc(' ', stdout);");
                        if (isString) output.Append(pad).Append("fputs(").Append(text).AppendLine(", stdout);");
                        else if (isVariable) output.Append(pad).Append("fputs(rx_var_").Append(text).AppendLine(", stdout);");
                        else if (isNumber) output.Append(pad).Append("printf(\"%.15g\", (double)(").Append(text).AppendLine("));");
                        firstPart = false;
                    }
                    output.Append(pad).AppendLine("fputc('\\n', stdout);"); break;
                case RexxAssign assign:
                    if (assign.IsString) output.Append(pad).Append("(void)snprintf(rx_var_").Append(assign.Name).Append(", sizeof rx_var_").Append(assign.Name).Append(", \"%s\", ").Append(assign.Value).AppendLine(");");
                    else if (assign.IsVariable) output.Append(pad).Append("(void)snprintf(rx_var_").Append(assign.Name).Append(", sizeof rx_var_").Append(assign.Name).Append(", \"%s\", rx_var_").Append(assign.Value).AppendLine(");");
                    else output.Append(pad).Append("(void)snprintf(rx_var_").Append(assign.Name).Append(", sizeof rx_var_").Append(assign.Name).Append(", \"%.15g\", (double)(").Append(assign.Value).AppendLine("));");
                    break;
                case RexxIf conditional:
                    output.Append(pad).Append("if (").Append(conditional.Condition).AppendLine(")"); output.Append(pad).AppendLine("{"); Emit(output, conditional.Yes, indent + 1); output.Append(pad).AppendLine("}");
                    if (conditional.No.Count > 0) { output.Append(pad).AppendLine("else"); output.Append(pad).AppendLine("{"); Emit(output, conditional.No, indent + 1); output.Append(pad).AppendLine("}"); }
                    break;
                case RexxWhile loop: output.Append(pad).Append("while (").Append(loop.Condition).AppendLine(")"); output.Append(pad).AppendLine("{"); Emit(output, loop.Body, indent + 1); output.Append(pad).AppendLine("}"); break;
                case RexxDo loop when loop.Name is not null:
                    output.Append(pad).Append("for (double rx_index_").Append(loop.Name).Append(" = ").Append(loop.Start).Append("; ").Append(loop.Step).Append(" >= 0 ? rx_index_").Append(loop.Name).Append(" <= ").Append(loop.Finish).Append(" : rx_index_").Append(loop.Name).Append(" >= ").Append(loop.Finish).Append("; rx_index_").Append(loop.Name).Append(" += ").Append(loop.Step).AppendLine(")");
                    output.Append(pad).AppendLine("{"); output.Append(pad).Append("    (void)snprintf(rx_var_").Append(loop.Name).Append(", sizeof rx_var_").Append(loop.Name).Append(", \"%.15g\", rx_index_").Append(loop.Name).AppendLine(");"); Emit(output, loop.Body, indent + 1); output.Append(pad).AppendLine("}"); break;
                case RexxRawBlock block: Emit(output, block.Body, indent); break;
                case RexxExit exit: output.Append(pad).Append("return ").Append(exit.Value is null ? "0" : $"(int)({exit.Value})").AppendLine(";"); break;
            }
        }
    }

    private static string RemoveComments(string source)
    {
        string normalized = source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        StringBuilder result = new();
        bool inComment = false;
        char quote = '\0';
        int line = 1;
        int quoteLine = 1;
        for (int index = 0; index < normalized.Length; index++)
        {
            char current = normalized[index];
            if (current == '\n')
            {
                if (quote != '\0') Fail("Rexx string literals cannot span lines.", quoteLine);
                result.Append(current);
                line++;
                continue;
            }
            if (inComment)
            {
                if (current == '*' && index + 1 < normalized.Length && normalized[index + 1] == '/')
                {
                    inComment = false;
                    index++;
                    result.Append(' ');
                }
                continue;
            }
            if (quote != '\0')
            {
                result.Append(current);
                if (current == quote)
                {
                    if (index + 1 < normalized.Length && normalized[index + 1] == quote)
                    {
                        result.Append(normalized[++index]);
                    }
                    else quote = '\0';
                }
                continue;
            }
            if (current is '\'' or '"')
            {
                quote = current;
                quoteLine = line;
                result.Append(current);
            }
            else if (current == '/' && index + 1 < normalized.Length && normalized[index + 1] == '*')
            {
                inComment = true;
                index++;
                result.Append(' ');
            }
            else result.Append(current);
        }
        if (inComment) Fail("Unterminated Rexx comment.", line);
        if (quote != '\0') Fail("Unterminated Rexx string literal.", quoteLine);
        return result.ToString();
    }

    private static bool IsQuoted(string value) => value.Length >= 2 && value[0] is '\'' or '"' && value[^1] == value[0];
    private static string Unquote(string value) => value[1..^1].Replace(new string(value[0], 2), value[0].ToString(), StringComparison.Ordinal);
    private static string Normalize(string name) => name.ToUpperInvariant();
    private static string CQuote(string text) => "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "\\r", StringComparison.Ordinal).Replace("\t", "\\t", StringComparison.Ordinal) + "\"";
    private static void Fail(string message, int line) => throw new LanguageSyntaxException(new(message, line, 1));
}
