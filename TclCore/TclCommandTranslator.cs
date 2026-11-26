namespace TclCore;

internal sealed class TclCommandTranslator
{
    private const int StackCapacity = 256;
    private const int ArenaCapacity = 65536;
    private const int InputCapacity = 4096;
    private readonly string _source;
    private readonly List<TclProcedureNode> _procedures = [];
    private readonly HashSet<string> _procedureNames = new(StringComparer.Ordinal);
    private readonly SortedSet<string> _variables = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _variableIds = new(StringComparer.Ordinal);

    public TclCommandTranslator(string source) => _source = source;

    public string Translate()
    {
        TclScriptNode program = ParseScript(_source, true);
        foreach (TclProcedureNode procedure in _procedures)
            ValidateCalls(procedure.Body);
        ValidateCalls(program.Statements);
        StringBuilder output = new();
        EmitRuntime(output);
        foreach (TclProcedureNode procedure in _procedures)
            output.Append("static const char *tcl_proc_").Append(procedure.Name).Append('(').Append(ParameterList(procedure)).AppendLine(");");
        if (_procedures.Count > 0) output.AppendLine();
        foreach (TclProcedureNode procedure in _procedures)
        {
            output.Append("static const char *tcl_proc_").Append(procedure.Name).Append('(').Append(ParameterList(procedure)).AppendLine(")");
            output.AppendLine("{");
            output.AppendLine("    if (!tcl_frame_push()) return \"\";");
            for (int parameterIndex = 0; parameterIndex < procedure.Parameters.Count; parameterIndex++)
                output.Append("    tcl_frame_set(").Append(VariableId(procedure.Parameters[parameterIndex])).Append(", tcl_arg_").Append(parameterIndex).AppendLine(");");
            output.AppendLine("    const char *tcl_return_value = \"\";");
            EmitStatements(output, procedure.Body, 1, null, true);
            output.AppendLine("tcl_proc_done:");
            output.AppendLine("    tcl_frame_pop();");
            output.AppendLine("    return tcl_return_value;");
            output.AppendLine("}");
            output.AppendLine();
        }
        output.AppendLine("int main(void)");
        output.AppendLine("{");
        output.AppendLine("    if (!tcl_frame_push()) return 2;");
        EmitStatements(output, program.Statements, 1, null, false);
        output.AppendLine("    tcl_frame_pop();");
        output.AppendLine("    return 0;");
        output.AppendLine("}");
        return output.ToString();
    }

    private void EmitRuntime(StringBuilder output)
    {
        output.AppendLine("#include <ctype.h>");
        output.AppendLine("#include <errno.h>");
        output.AppendLine("#include <stddef.h>");
        output.AppendLine("#include <stdio.h>");
        output.AppendLine("#include <stdlib.h>");
        output.AppendLine("#include <string.h>");
        output.AppendLine();
        output.AppendLine("static void rb_console_write_text(const char *text);");
        output.AppendLine("static void rb_console_newline(void);");
        output.AppendLine("static int rb_console_read_line(char *buffer, size_t capacity);");
        output.AppendLine();
        output.Append("#define TCL_STACK_CAPACITY ").Append(StackCapacity).AppendLine();
        output.Append("#define TCL_ARENA_CAPACITY ").Append(ArenaCapacity).AppendLine();
        output.Append("#define TCL_INPUT_CAPACITY ").Append(InputCapacity).AppendLine();
        output.Append("#define TCL_VARIABLE_COUNT ").Append(Math.Max(1, _variableIds.Count)).AppendLine();
        output.AppendLine("static const char *tcl_frames[TCL_STACK_CAPACITY][TCL_VARIABLE_COUNT];");
        output.AppendLine("static size_t tcl_frame_depth;");
        output.AppendLine("static char tcl_arena[TCL_ARENA_CAPACITY];");
        output.AppendLine("static size_t tcl_arena_used;");
        output.AppendLine("static void tcl_fail(const char *message) { rb_console_write_text(message); rb_console_newline(); exit(2); }");
        output.AppendLine("static const char *tcl_store(const char *value) {");
        output.AppendLine("    if (!value) value = \"\";");
        output.AppendLine("    size_t length = strlen(value) + 1;");
        output.AppendLine("    if (length > TCL_ARENA_CAPACITY - tcl_arena_used) tcl_fail(\"Tcl string arena exhausted\");");
        output.AppendLine("    char *stored = tcl_arena + tcl_arena_used; memcpy(stored, value, length); tcl_arena_used += length; return stored;");
        output.AppendLine("}");
        output.AppendLine("static int tcl_frame_push(void) {");
        output.AppendLine("    if (tcl_frame_depth == TCL_STACK_CAPACITY) { tcl_fail(\"Tcl procedure stack limit exceeded\"); return 0; }");
        output.AppendLine("    for (size_t i = 0; i < TCL_VARIABLE_COUNT; ++i) tcl_frames[tcl_frame_depth][i] = \"\";");
        output.AppendLine("    ++tcl_frame_depth; return 1;");
        output.AppendLine("}");
        output.AppendLine("static void tcl_frame_pop(void) { if (tcl_frame_depth) --tcl_frame_depth; }");
        output.AppendLine("static const char *tcl_frame_get(size_t slot) { return tcl_frame_depth && slot < TCL_VARIABLE_COUNT ? tcl_frames[tcl_frame_depth - 1][slot] : \"\"; }");
        output.AppendLine("static void tcl_frame_set(size_t slot, const char *value) { if (!tcl_frame_depth || slot >= TCL_VARIABLE_COUNT) tcl_fail(\"Invalid Tcl variable slot\"); tcl_frames[tcl_frame_depth - 1][slot] = tcl_store(value); }");
        output.AppendLine("static const char *tcl_number(double value) { char buffer[64]; (void)snprintf(buffer, sizeof buffer, \"%.15g\", value); return tcl_store(buffer); }");
        output.AppendLine("static double tcl_numeric(const char *value) { char *end = NULL; errno = 0; double number = strtod(value ? value : \"\", &end); return end == (value ? value : \"\") || errno == ERANGE ? 0.0 : number; }");
        output.AppendLine("static const char *tcl_string_index(const char *value, long index) { size_t length = strlen(value); if (index < 0 || (unsigned long)index >= length) return tcl_store(\"\"); char buffer[2] = { value[index], 0 }; return tcl_store(buffer); }");
        output.AppendLine("static const char *tcl_string_range(const char *value, long first, long last) { size_t length = strlen(value); if (first < 0) first = 0; if (last < 0 || (unsigned long)first >= length || first > last) return tcl_store(\"\"); if ((unsigned long)last >= length) last = (long)length - 1; size_t count = (size_t)(last - first + 1); char *buffer = (char *)malloc(count + 1); if (!buffer) tcl_fail(\"Tcl temporary allocation failed\"); memcpy(buffer, value + first, count); buffer[count] = 0; const char *result = tcl_store(buffer); free(buffer); return result; }");
        output.AppendLine("static const char *tcl_string_case(const char *value, int upper) { size_t length = strlen(value); char *buffer = (char *)malloc(length + 1); if (!buffer) tcl_fail(\"Tcl temporary allocation failed\"); for (size_t i = 0; i < length; ++i) buffer[i] = (char)(upper ? toupper((unsigned char)value[i]) : tolower((unsigned char)value[i])); buffer[length] = 0; const char *result = tcl_store(buffer); free(buffer); return result; }");
        output.AppendLine("static const char *tcl_string_trim(const char *value, int mode) { const char *first = value; size_t length = strlen(value); if (mode != 2) while (*first && isspace((unsigned char)*first)) ++first; if (mode != 1) while (length && isspace((unsigned char)value[length - 1])) --length; size_t begin = (size_t)(first - value); char *buffer = (char *)malloc(length - begin + 1); if (!buffer) tcl_fail(\"Tcl temporary allocation failed\"); memcpy(buffer, first, length - begin); buffer[length - begin] = 0; const char *result = tcl_store(buffer); free(buffer); return result; }");
        output.AppendLine("static long tcl_string_find(const char *value, const char *needle, int reverse) { if (!*needle) return reverse ? (long)strlen(value) : 0L; const char *found = NULL; if (!reverse) found = strstr(value, needle); else { const char *at = value; while ((at = strstr(at, needle)) != NULL) { found = at; ++at; } } return found ? (long)(found - value) : -1L; }");
        output.AppendLine("static const char *tcl_read_string(void) { char buffer[TCL_INPUT_CAPACITY]; if (!rb_console_read_line(buffer, sizeof buffer)) return NULL; return tcl_store(buffer); }");
        output.AppendLine();
    }

    private TclScriptNode ParseScript(string script, bool topLevel)
    {
        List<TclTokenNode> tokens = TclLexer.Tokenize(script);
        List<TclStatementNode> statements = [];
        int position = 0;
        while (position < tokens.Count && tokens[position].Kind != TclTokenKindNode.End)
        {
            while (tokens[position].Kind == TclTokenKindNode.Separator) position++;
            if (tokens[position].Kind == TclTokenKindNode.End) break;
            TclTokenNode command = tokens[position++];
            if (command.Kind != TclTokenKindNode.Word) Error("Expected a Tcl command name.", command);
            List<TclTokenNode> args = [];
            while (tokens[position].Kind is not (TclTokenKindNode.Separator or TclTokenKindNode.End)) args.Add(tokens[position++]);
            if (command.Text == "proc")
            {
                if (!topLevel) Error("Procedures must be declared at top level.", command);
                Count(args, 3, command, "proc name {parameters} {body}");
                string name = Name(args[0]);
                if (!_procedureNames.Add(name)) Error($"Duplicate procedure '{name}'.", args[0]);
                if (args[1].Kind != TclTokenKindNode.Group || args[2].Kind != TclTokenKindNode.Group) Error("proc parameters and body must be braced.", args[1]);
                List<string> parameters = TclLexer.Tokenize(args[1].Text).Where(token => token.Kind != TclTokenKindNode.End).Select(Name).ToList();
                if (parameters.Distinct(StringComparer.Ordinal).Count() != parameters.Count) Error("Duplicate procedure parameter.", args[1]);
                foreach (string parameter in parameters) { _variables.Add(parameter); _ = VariableId(parameter); }
                TclProcedureNode procedure = new(name, parameters, []);
                _procedures.Add(procedure);
                procedure.Body.AddRange(ParseScript(args[2].Text, false).Statements);
                continue;
            }
            statements.Add(ParseCommand(command, args, topLevel));
        }
        return new(statements);
    }

    private TclStatementNode ParseCommand(TclTokenNode command, IReadOnlyList<TclTokenNode> args, bool topLevel)
    {
        switch (command.Text)
        {
            case "set":
                Count(args, 2, command, "set name value");
                string variable = Name(args[0]); _variables.Add(variable);
                return new TclSetNode(variable, Value(args[1]));
            case "puts":
                bool noNewline = args.Count > 0 && args[0].Text == "-nonewline";
                int outputIndex = noNewline ? 1 : 0;
                if (args.Count == outputIndex + 2 && args[outputIndex].Text == "stdout") outputIndex++;
                if (args.Count != outputIndex + 1) Error("Expected puts ?-nonewline? ?stdout? value.", command);
                return new TclPutsNode(Value(args[outputIndex]), !noNewline);
            case "gets":
                string target;
                if (args.Count == 1) target = Name(args[0]);
                else if (args.Count == 2 && args[0].Text == "stdin") target = Name(args[1]);
                else { Error("Expected gets ?stdin? variableName.", command); return null!; }
                _variables.Add(target); return new TclGetsNode(target);
            case "expr":
                Count(args, 1, command, "expr {expression}");
                if (args[0].Kind != TclTokenKindNode.Group) Error("expr requires one braced expression.", args[0]);
                _ = CompileExpression(args[0].Text, args[0]);
                return new TclExprNode(args[0].Text);
            case "if": return ParseIf(command, args);
            case "while":
                Count(args, 2, command, "while {condition} {body}");
                RequireGroups(args, command);
                _ = CompileExpression(args[0].Text, args[0]);
                return new TclWhileNode(args[0].Text, ParseScript(args[1].Text, false).Statements);
            case "for":
                Count(args, 4, command, "for {start} {test} {next} {body}"); RequireGroups(args, command);
                _ = CompileExpression(args[1].Text, args[1]);
                return new TclForNode(ParseScript(args[0].Text, false).Statements, args[1].Text, ParseScript(args[2].Text, false).Statements, ParseScript(args[3].Text, false).Statements);
            case "foreach":
                Count(args, 3, command, "foreach variable {list} {body}");
                if (args[1].Kind != TclTokenKindNode.Group || args[2].Kind != TclTokenKindNode.Group) Error("foreach list and body must be braced.", command);
                string itemVariable = Name(args[0]); _variables.Add(itemVariable);
                List<string> items = TclLexer.Tokenize(args[1].Text).Where(token => token.Kind != TclTokenKindNode.End).Select(token => LiteralValue(token)).ToList();
                return new TclForeachNode(itemVariable, items, ParseScript(args[2].Text, false).Statements);
            case "return":
                if (args.Count > 1) Error("return accepts at most one value.", command);
                return new TclReturnNode(args.Count == 0 ? "\"\"" : EmitValue(args[0]));
            case "break": case "continue":
                Count(args, 0, command, command.Text); return new TclFlowNode(command.Text);
            case "string":
                if (args.Count < 2) Error("Expected string subcommand arguments.", command);
                foreach (TclTokenNode argument in args.Skip(1)) _ = EmitValue(argument);
                return new TclStringCommandNode(args.ToList());
        }
        if (_procedureNames.Contains(command.Text))
        {
            TclProcedureNode procedure = _procedures.First(item => item.Name == command.Text);
            if (args.Count != procedure.Parameters.Count) Error($"Procedure '{procedure.Name}' expects {procedure.Parameters.Count} argument(s).", command);
            return new TclCallNode(procedure.Name, args.Select(EmitValue).ToList());
        }
        if (topLevel && command.Text.Length > 0) Error($"Unsupported Tcl command '{command.Text}'.", command);
        Error($"Unsupported Tcl command '{command.Text}'.", command);
        return null!;
    }

    private TclIfNode ParseIf(TclTokenNode command, IReadOnlyList<TclTokenNode> args)
    {
        if (args.Count < 2 || args[0].Kind != TclTokenKindNode.Group || args[1].Kind != TclTokenKindNode.Group) Error("Expected if {condition} {body} with optional elseif/else clauses.", command);
        _ = CompileExpression(args[0].Text, args[0]);
        List<(string Condition, List<TclStatementNode> Body)> branches = [(args[0].Text, ParseScript(args[1].Text, false).Statements)];
        List<TclStatementNode> otherwise = [];
        int index = 2;
        while (index < args.Count)
        {
            if (args[index].Text == "elseif" && index + 2 < args.Count && args[index + 1].Kind == TclTokenKindNode.Group && args[index + 2].Kind == TclTokenKindNode.Group)
            {
                _ = CompileExpression(args[index + 1].Text, args[index + 1]);
                branches.Add((args[index + 1].Text, ParseScript(args[index + 2].Text, false).Statements)); index += 3; continue;
            }
            if (args[index].Text == "else" && index + 1 < args.Count && args[index + 1].Kind == TclTokenKindNode.Group && index + 2 == args.Count)
            {
                otherwise = ParseScript(args[index + 1].Text, false).Statements; index += 2; break;
            }
            Error("Malformed elseif/else clause.", args[index]);
        }
        return new(branches, otherwise);
    }

    private (string Code, bool String) Value(TclTokenNode token)
    {
        switch (token.Kind)
        {
            case TclTokenKindNode.Number: return (CQuote(token.Text), true);
            case TclTokenKindNode.String: case TclTokenKindNode.Group: return (CQuote(Unescape(token.Text)), true);
            case TclTokenKindNode.Variable: _variables.Add(token.Text); return ("tcl_frame_get(" + VariableId(token.Text) + ")", true);
            case TclTokenKindNode.Bracket: return (BracketValue(token), true);
            case TclTokenKindNode.Word when Regex.IsMatch(token.Text, "^\\$[A-Za-z_][A-Za-z0-9_]*$"):
                string variable = token.Text[1..]; _variables.Add(variable); return ("tcl_frame_get(" + VariableId(variable) + ")", true);
            case TclTokenKindNode.Word: return (CQuote(token.Text), true);
            default: throw Syntax("Unsupported value syntax.", token);
        }
    }

    private string EmitValue(TclTokenNode token) => Value(token).Code;

    private string BracketValue(TclTokenNode token)
    {
        List<TclTokenNode> command = TclLexer.Tokenize(token.Text).Where(item => item.Kind is not (TclTokenKindNode.End or TclTokenKindNode.Separator)).ToList();
        if (command.Count == 0) Error("Empty command substitution.", token);
        if (command[0].Text == "expr" && command.Count == 2 && command[1].Kind == TclTokenKindNode.Group)
            return "tcl_number((double)(" + CompileExpression(command[1].Text, command[1]) + "))";
        if (command[0].Text == "string") return EmitStringCommand(command.Skip(1).ToList(), token);
        if (_procedureNames.Contains(command[0].Text))
        {
            TclProcedureNode procedure = _procedures.First(item => item.Name == command[0].Text);
            List<TclTokenNode> arguments = command.Skip(1).ToList();
            if (arguments.Count != procedure.Parameters.Count) Error($"Procedure '{procedure.Name}' expects {procedure.Parameters.Count} argument(s).", token);
            return "tcl_proc_" + procedure.Name + "(" + string.Join(", ", arguments.Select(EmitValue)) + ")";
        }
        Error("Supported substitutions are [expr {...}], [string ...], and [procedure arguments].", token);
        return "\"\"";
    }

    private string EmitStringCommand(IReadOnlyList<TclTokenNode> args, TclTokenNode origin)
    {
        if (args.Count == 0) Error("Expected string subcommand arguments.", origin);
        string subcommand = args[0].Text;
        List<string> values = args.Skip(1).Select(EmitValue).ToList();
        string Need(int count) { if (values.Count != count) Error($"string {subcommand} expects {count} argument(s).", origin); return values[0]; }
        switch (subcommand)
        {
            case "length": return "tcl_number((double)strlen(" + Need(1) + "))";
            case "equal": if (values.Count != 2) Error("string equal expects two strings.", origin); return "tcl_number(strcmp(" + values[0] + ", " + values[1] + ") == 0)";
            case "compare": if (values.Count != 2) Error("string compare expects two strings.", origin); return "tcl_number((double)strcmp(" + values[0] + ", " + values[1] + "))";
            case "first": case "last": if (values.Count != 2) Error($"string {subcommand} expects a substring and a string.", origin); return "tcl_number((double)tcl_string_find(" + values[1] + ", " + values[0] + ", " + (subcommand == "last" ? "1" : "0") + "))";
            case "index": if (values.Count != 2) Error("string index expects a string and index.", origin); return "tcl_string_index(" + values[0] + ", (long)tcl_numeric(" + values[1] + "))";
            case "range": if (values.Count != 3) Error("string range expects a string and two indices.", origin); return "tcl_string_range(" + values[0] + ", (long)tcl_numeric(" + values[1] + "), (long)tcl_numeric(" + values[2] + "))";
            case "tolower": case "toupper": return "tcl_string_case(" + Need(1) + ", " + (subcommand == "toupper" ? "1" : "0") + ")";
            case "trim": case "trimleft": case "trimright": return "tcl_string_trim(" + Need(1) + ", " + (subcommand == "trimleft" ? "1" : subcommand == "trimright" ? "2" : "0") + ")";
            default: Error($"Unsupported string subcommand '{subcommand}'.", args[0]); return "\"\"";
        }
    }

    private string CompileExpression(string expression, TclTokenNode origin)
    {
        string text = expression.Trim();
        string operand = @"(?<left>\$[A-Za-z_][A-Za-z0-9_]*|""(?:\\.|[^""\\])*""|[A-Za-z_][A-Za-z0-9_]*|[-+]?(?:\d+(?:\.\d*)?|\.\d+))\s+(?<op>eq|ne)\s+(?<right>\$[A-Za-z_][A-Za-z0-9_]*|""(?:\\.|[^""\\])*""|[A-Za-z_][A-Za-z0-9_]*|[-+]?(?:\d+(?:\.\d*)?|\.\d+))";
        text = Regex.Replace(text, operand, match =>
        {
            if (IsInsideQuotedLiteral(text, match.Index)) return match.Value;
            string RenderOperand(string value)
            {
                if (value.StartsWith('$'))
                {
                    string name = value[1..]; _variables.Add(name);
                    return "tcl_frame_get(" + VariableId(name) + ")";
                }
                return CQuote(value.StartsWith('"') ? Unescape(value[1..^1]) : value);
            }
            string comparison = match.Groups["op"].Value.Equals("eq", StringComparison.OrdinalIgnoreCase) ? "==" : "!=";
            return "(strcmp(" + RenderOperand(match.Groups["left"].Value) + ", " + RenderOperand(match.Groups["right"].Value) + ") " + comparison + " 0)";
        }, RegexOptions.IgnoreCase);
        text = ReplaceOutsideQuotes(text, segment =>
        {
            segment = Regex.Replace(segment, @"\$([A-Za-z_][A-Za-z0-9_]*)", match =>
            {
                string name = match.Groups[1].Value; _variables.Add(name);
                return "tcl_numeric(tcl_frame_get(" + VariableId(name) + "))";
            });
            segment = Regex.Replace(segment, @"\band\b", "&&", RegexOptions.IgnoreCase);
            segment = Regex.Replace(segment, @"\bor\b", "||", RegexOptions.IgnoreCase);
            return Regex.Replace(segment, @"\bnot\b", "!", RegexOptions.IgnoreCase);
        });
        if (!Regex.IsMatch(text, @"^[A-Za-z0-9_+\-*/%().<>=!&|,"" \t]+$")) Error("Unsupported Tcl expression syntax.", origin);
        string identifiers = Regex.Replace(text, @"""(?:\\.|[^""\\])*""", "\"\"");
        foreach (Match identifier in Regex.Matches(identifiers, @"\b[A-Za-z_][A-Za-z0-9_]*\b"))
            if (identifier.Value is not ("strcmp" or "tcl_frame_get" or "tcl_numeric")) Error("Unsupported Tcl expression syntax.", origin);
        return text;
    }

    private static bool IsInsideQuotedLiteral(string source, int position)
    {
        bool quoted = false;
        for (int index = 0; index < position; index++)
        {
            if (source[index] == '\\' && quoted && index + 1 < position) { index++; continue; }
            if (source[index] == '"') quoted = !quoted;
        }
        return quoted;
    }

    private static string ReplaceOutsideQuotes(string source, Func<string, string> replace)
    {
        StringBuilder result = new();
        int segmentStart = 0, index = 0;
        while (index < source.Length)
        {
            if (source[index] != '"') { index++; continue; }
            result.Append(replace(source[segmentStart..index]));
            int quoteStart = index++;
            while (index < source.Length)
            {
                if (source[index] == '\\' && index + 1 < source.Length) { index += 2; continue; }
                if (source[index++] == '"') break;
            }
            result.Append(source[quoteStart..index]);
            segmentStart = index;
        }
        result.Append(replace(source[segmentStart..]));
        return result.ToString();
    }

    private void EmitStatements(StringBuilder output, IReadOnlyList<TclStatementNode> statements, int indent, string? continueLabel, bool inProcedure)
    {
        string Pad(int level) => new(' ', level * 4);
        foreach (TclStatementNode statement in statements)
        {
            string pad = Pad(indent);
            switch (statement)
            {
                case TclSetNode set: output.Append(pad).Append("tcl_frame_set(").Append(VariableId(set.Name)).Append(", ").Append(set.Value.Code).AppendLine(");"); break;
                case TclPutsNode puts:
                    output.Append(pad).Append("rb_console_write_text(").Append(puts.Value.Code).AppendLine(");");
                    if (puts.Newline) output.Append(pad).AppendLine("rb_console_newline();"); break;
                case TclGetsNode gets:
                    output.Append(pad).AppendLine("{ const char *tcl_line = tcl_read_string();");
                    output.Append(pad).Append("    tcl_frame_set(").Append(VariableId(gets.Name)).AppendLine(", tcl_line ? tcl_line : \"\");");
                    output.Append(pad).AppendLine("}"); break;
                case TclExprNode expr: output.Append(pad).Append("(void)tcl_number((double)(").Append(CompileExpression(expr.Expression, new(expr.Expression, TclTokenKindNode.Group, 1, 1))).AppendLine("));"); break;
                case TclIfNode conditional:
                    for (int i = 0; i < conditional.Branches.Count; i++)
                    {
                        output.Append(pad).Append(i == 0 ? "if (" : "else if (").Append(CompileExpression(conditional.Branches[i].Condition, new(conditional.Branches[i].Condition, TclTokenKindNode.Group, 1, 1))).AppendLine(")");
                        output.Append(pad).AppendLine("{"); EmitStatements(output, conditional.Branches[i].Body, indent + 1, continueLabel, inProcedure); output.Append(pad).AppendLine("}");
                    }
                    if (conditional.Otherwise.Count > 0) { output.Append(pad).AppendLine("else"); output.Append(pad).AppendLine("{"); EmitStatements(output, conditional.Otherwise, indent + 1, continueLabel, inProcedure); output.Append(pad).AppendLine("}"); } break;
                case TclWhileNode loop:
                    output.Append(pad).Append("while (").Append(CompileExpression(loop.Condition, new(loop.Condition, TclTokenKindNode.Group, 1, 1))).AppendLine(")");
                    output.Append(pad).AppendLine("{"); EmitStatements(output, loop.Body, indent + 1, null, inProcedure); output.Append(pad).AppendLine("}"); break;
                case TclForNode loop:
                    EmitStatements(output, loop.Start, indent, continueLabel, inProcedure);
                    output.Append(pad).AppendLine("while (1)"); output.Append(pad).AppendLine("{");
                    output.Append(Pad(indent + 1)).Append("if (!( ").Append(CompileExpression(loop.Condition, new(loop.Condition, TclTokenKindNode.Group, 1, 1))).AppendLine(")) break;");
                    string? nextLabel = ContainsLoopContinue(loop.Body) ? "tcl_for_next_" + Guid.NewGuid().ToString("N") : null;
                    EmitStatements(output, loop.Body, indent + 1, nextLabel, inProcedure);
                    if (nextLabel is not null) output.Append(nextLabel).AppendLine(":;");
                    EmitStatements(output, loop.Next, indent + 1, continueLabel, inProcedure);
                    output.Append(pad).AppendLine("}"); break;
                case TclForeachNode loop:
                    string array = "tcl_foreach_values_" + Guid.NewGuid().ToString("N");
                    string index = "tcl_foreach_index_" + Guid.NewGuid().ToString("N");
                    output.Append(pad).Append("{ static const char *const ").Append(array).Append("[] = {");
                    output.Append(string.Join(", ", loop.Values.Select(CQuote)));
                    if (loop.Values.Count == 0) output.Append("\"\"");
                    output.AppendLine("};");
                    output.Append(pad).Append("    for (size_t ").Append(index).Append(" = 0; ").Append(index).Append(" < ").Append(loop.Values.Count).AppendLine("; ++" + index + ")");
                    output.Append(pad).AppendLine("    {");
                    output.Append(Pad(indent + 2)).Append("tcl_frame_set(").Append(VariableId(loop.Variable)).Append(", ").Append(array).Append('[').Append(index).AppendLine("]); ");
                    string? eachNext = ContainsLoopContinue(loop.Body) ? "tcl_foreach_next_" + Guid.NewGuid().ToString("N") : null;
                    EmitStatements(output, loop.Body, indent + 2, eachNext, inProcedure);
                    if (eachNext is not null) output.Append(Pad(indent + 2)).Append(eachNext).AppendLine(":;");
                    output.Append(pad).AppendLine("    }"); output.Append(pad).AppendLine("}"); break;
                case TclReturnNode ret:
                    if (!inProcedure) throw new LanguageSyntaxException(new("return is valid only inside a procedure.", 1, 1));
                    output.Append(pad).Append("tcl_return_value = ").Append(ret.Value).AppendLine(";"); output.Append(pad).AppendLine("goto tcl_proc_done;"); break;
                case TclFlowNode flow:
                    if (flow.Keyword == "continue" && continueLabel is not null) output.Append(pad).Append("goto ").Append(continueLabel).AppendLine(";");
                    else output.Append(pad).Append(flow.Keyword).AppendLine(";"); break;
                case TclCallNode call: output.Append(pad).Append("(void)tcl_proc_").Append(call.Name).Append('(').Append(string.Join(", ", call.Arguments)).AppendLine(");"); break;
                case TclStringCommandNode stringCommand: output.Append(pad).Append("(void)").Append(EmitStringCommand(stringCommand.Arguments, new("string", TclTokenKindNode.Word, 1, 1))).AppendLine(";"); break;
            }
        }
    }

    private static bool ContainsLoopContinue(IEnumerable<TclStatementNode> statements) => statements.Any(statement => statement switch
    {
        TclFlowNode flow => flow.Keyword == "continue",
        TclIfNode conditional => conditional.Branches.Any(branch => ContainsLoopContinue(branch.Body)) || ContainsLoopContinue(conditional.Otherwise),
        _ => false
    });

    private void ValidateCalls(IEnumerable<TclStatementNode> statements, int loopDepth = 0)
    {
        foreach (TclStatementNode statement in statements)
        {
            switch (statement)
            {
                case TclCallNode call when !_procedureNames.Contains(call.Name): throw new LanguageSyntaxException(new($"Unknown procedure '{call.Name}'.", 1, 1));
                case TclFlowNode flow when loopDepth == 0: throw new LanguageSyntaxException(new($"{flow.Keyword} is valid only inside a loop.", 1, 1));
                case TclIfNode conditional:
                    foreach ((_, List<TclStatementNode> body) in conditional.Branches) ValidateCalls(body, loopDepth);
                    ValidateCalls(conditional.Otherwise, loopDepth); break;
                case TclWhileNode loop: ValidateCalls(loop.Body, loopDepth + 1); break;
                case TclForNode loop: ValidateCalls(loop.Start, loopDepth); ValidateCalls(loop.Next, loopDepth); ValidateCalls(loop.Body, loopDepth + 1); break;
                case TclForeachNode loop: ValidateCalls(loop.Body, loopDepth + 1); break;
            }
        }
    }

    private string ParameterList(TclProcedureNode procedure) => procedure.Parameters.Count == 0 ? "void" : string.Join(", ", procedure.Parameters.Select((_, index) => "const char *tcl_arg_" + index));
    private int VariableId(string name)
    {
        if (_variableIds.TryGetValue(name, out int id)) return id;
        id = _variableIds.Count;
        _variableIds.Add(name, id);
        _variables.Add(name);
        return id;
    }
    private static string Name(TclTokenNode token)
    {
        string text = token.Kind == TclTokenKindNode.Variable ? token.Text : token.Text;
        if (!Regex.IsMatch(text, "^[A-Za-z_][A-Za-z0-9_]*$")) throw Syntax("Expected a simple variable or procedure name.", token);
        return text;
    }
    private static string LiteralValue(TclTokenNode token) => token.Kind is TclTokenKindNode.String or TclTokenKindNode.Group ? Unescape(token.Text) : token.Text.TrimStart('$');
    private static string CQuote(string text) => "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal).Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\t", "\\t", StringComparison.Ordinal) + "\"";
    private static string Unescape(string text) => text.Replace("\\n", "\n", StringComparison.Ordinal).Replace("\\r", "\r", StringComparison.Ordinal).Replace("\\t", "\t", StringComparison.Ordinal).Replace("\\\"", "\"", StringComparison.Ordinal).Replace("\\\\", "\\", StringComparison.Ordinal);
    private static void Count(IReadOnlyList<TclTokenNode> args, int count, TclTokenNode command, string form) { if (args.Count != count) throw Syntax($"Expected {form}.", command); }
    private static void RequireGroups(IReadOnlyList<TclTokenNode> args, TclTokenNode command) { if (args.Any(token => token.Kind != TclTokenKindNode.Group)) throw Syntax("Loop conditions and bodies must be braced.", command); }
    private static LanguageSyntaxException Syntax(string message, TclTokenNode token) => new(new(message, token.Line, token.Column));
    private static void Error(string message, TclTokenNode token) => throw Syntax(message, token);

    private enum TclTokenKindNode { Word, Number, String, Variable, Group, Bracket, Separator, End }
    private sealed record TclTokenNode(string Text, TclTokenKindNode Kind, int Line, int Column);
    private sealed record TclScriptNode(List<TclStatementNode> Statements);
    private sealed record TclProcedureNode(string Name, List<string> Parameters, List<TclStatementNode> Body);
    private abstract record TclStatementNode;
    private sealed record TclSetNode(string Name, (string Code, bool String) Value) : TclStatementNode;
    private sealed record TclPutsNode((string Code, bool String) Value, bool Newline) : TclStatementNode;
    private sealed record TclGetsNode(string Name) : TclStatementNode;
    private sealed record TclExprNode(string Expression) : TclStatementNode;
    private sealed record TclIfNode(List<(string Condition, List<TclStatementNode> Body)> Branches, List<TclStatementNode> Otherwise) : TclStatementNode;
    private sealed record TclWhileNode(string Condition, List<TclStatementNode> Body) : TclStatementNode;
    private sealed record TclForNode(List<TclStatementNode> Start, string Condition, List<TclStatementNode> Next, List<TclStatementNode> Body) : TclStatementNode;
    private sealed record TclForeachNode(string Variable, List<string> Values, List<TclStatementNode> Body) : TclStatementNode;
    private sealed record TclReturnNode(string Value) : TclStatementNode;
    private sealed record TclFlowNode(string Keyword) : TclStatementNode;
    private sealed record TclCallNode(string Name, List<string> Arguments) : TclStatementNode;
    private sealed record TclStringCommandNode(List<TclTokenNode> Arguments) : TclStatementNode;

    private static class TclLexer
    {
        public static List<TclTokenNode> Tokenize(string source)
        {
            List<TclTokenNode> tokens = [];
            int index = 0, line = 1, column = 1;
            while (index < source.Length)
            {
                char current = source[index];
                if (current is '\r' or '\n' or ';')
                {
                    int tokenLine = line, tokenColumn = column;
                    if (current == '\r' && index + 1 < source.Length && source[index + 1] == '\n') index++;
                    index++; if (current is '\r' or '\n') { line++; column = 1; } else column++;
                    tokens.Add(new(";", TclTokenKindNode.Separator, tokenLine, tokenColumn)); continue;
                }
                if (char.IsWhiteSpace(current)) { index++; column++; continue; }
                if (current == '#') { while (index < source.Length && source[index] is not ('\r' or '\n')) { index++; column++; } continue; }
                int start = index, startLine = line, startColumn = column;
                if (current is '{' or '[')
                {
                    char open = current, close = open == '{' ? '}' : ']'; int depth = 1; index++; column++;
                    while (index < source.Length && depth > 0)
                    {
                        char value = source[index++];
                        if (value == '\\' && index < source.Length) { index++; column += 2; continue; }
                        if (value == open) depth++; else if (value == close) depth--;
                        if (value == '\n') { line++; column = 1; } else column++;
                    }
                    if (depth != 0) throw new LanguageSyntaxException(new($"Unterminated '{open}' group.", startLine, startColumn));
                    tokens.Add(new(source[(start + 1)..(index - 1)], open == '{' ? TclTokenKindNode.Group : TclTokenKindNode.Bracket, startLine, startColumn)); continue;
                }
                if (current == '"')
                {
                    index++; column++; StringBuilder value = new(); bool closed = false;
                    while (index < source.Length)
                    {
                        char item = source[index++]; column++;
                        if (item == '"') { closed = true; break; }
                        if (item == '\\' && index < source.Length) { value.Append(item).Append(source[index++]); column++; }
                        else { if (item == '\n') { line++; column = 1; } value.Append(item); }
                    }
                    if (!closed) throw new LanguageSyntaxException(new("Unterminated quoted string.", startLine, startColumn));
                    tokens.Add(new(value.ToString(), TclTokenKindNode.String, startLine, startColumn)); continue;
                }
                if (current == '$')
                {
                    index++; column++; while (index < source.Length && (char.IsLetterOrDigit(source[index]) || source[index] == '_')) { index++; column++; }
                    if (index == start + 1) throw new LanguageSyntaxException(new("Expected variable name after '$'.", startLine, startColumn));
                    tokens.Add(new(source[(start + 1)..index], TclTokenKindNode.Variable, startLine, startColumn)); continue;
                }
                while (index < source.Length && !char.IsWhiteSpace(source[index]) && source[index] is not ';' and not '{' and not '[' and not '"') { index++; column++; }
                string word = source[start..index];
                TclTokenKindNode kind = double.TryParse(word, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _) ? TclTokenKindNode.Number : TclTokenKindNode.Word;
                tokens.Add(new(word, kind, startLine, startColumn));
            }
            tokens.Add(new("<end>", TclTokenKindNode.End, line, column));
            return tokens;
        }
    }
}
