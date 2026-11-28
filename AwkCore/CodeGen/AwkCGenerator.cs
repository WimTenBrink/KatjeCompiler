namespace AwkCore.CodeGen;

internal sealed class AwkCGenerator
{
    private static readonly HashSet<string> StringReturningFunctions = new(StringComparer.OrdinalIgnoreCase)
    {
        "rb_args_get", "rb_args_option", "rb_env_get", "rb_json_load", "rb_json_get_text",
        "rb_json_encode", "rb_json_get_string_path", "rb_crypto_base64_text", "rb_crypto_base64_decode_text",
        "rb_crypto_hex_text", "rb_crypto_hex_decode_text", "rb_crypto_sha1_text", "rb_crypto_sha224_text",
        "rb_crypto_sha256_text", "rb_hash_sha256_hex", "rb_base64_encode", "rb_base64_decode",
        "rb_datetime_format_value", "rb_time_iso8601", "KEYBOARD_READ_CHARACTER"
    };
    private readonly HashSet<string> _variables = new(StringComparer.Ordinal);
    private readonly StringBuilder _output = new();
    private int _indent;
    private bool _inRecordRule;

    public string Generate(AwkProgram program)
    {
        _variables.Clear();
        Collect(program.Begin);
        foreach (AwkRule rule in program.Rules)
        {
            if (rule.Pattern is not null) Collect(rule.Pattern);
            Collect(rule.Statements);
        }
        Collect(program.End);

        _output.Clear();
        _indent = 0;
        Line("#include <stdio.h>");
        Line("#include <string.h>");
        Line();
        Line("static char __awk_record[4096];");
        Line("static long __awk_NR;");
        foreach (string variable in _variables.Order(StringComparer.Ordinal)) Line($"static double {VariableName(variable)};");
        Line();
        Line("int main(void)");
        Line("{");
        _indent++;
        EmitStatements(program.Begin, false);
        Line("while (fgets(__awk_record, sizeof __awk_record, stdin) != NULL)");
        Line("{");
        _indent++;
        Line("++__awk_NR;");
        Line("size_t __awk_len = strlen(__awk_record);");
        Line("if (__awk_len > 0 && __awk_record[__awk_len - 1] == '\\n') __awk_record[--__awk_len] = '\\0';");
        Line("if (__awk_len > 0 && __awk_record[__awk_len - 1] == '\\r') __awk_record[--__awk_len] = '\\0';");
        foreach (AwkRule rule in program.Rules)
        {
            if (rule.Pattern is null) EmitStatements(rule.Statements, true);
            else
            {
                Line($"if ({Condition(rule.Pattern)})");
                Line("{");
                _indent++;
                EmitStatements(rule.Statements, true);
                _indent--;
                Line("}");
            }
        }
        _indent--;
        Line("}");
        EmitStatements(program.End, false);
        Line("return 0;");
        _indent--;
        Line("}");
        return _output.ToString();
    }

    private void EmitStatements(IReadOnlyList<AwkStatement> statements, bool inRecordRule)
    {
        bool previous = _inRecordRule;
        _inRecordRule = inRecordRule;
        try
        {
            foreach (AwkStatement statement in statements) EmitStatement(statement);
        }
        finally
        {
            _inRecordRule = previous;
        }
    }

    private void EmitStatement(AwkStatement statement)
    {
        switch (statement)
        {
            case AwkPrint print:
                IReadOnlyList<AwkExpression> values = print.Values.Count == 0 ? [new AwkRecord()] : print.Values;
                for (int i = 0; i < values.Count; i++)
                {
                    if (i > 0) Line("fputc(' ', stdout);");
                    if (IsString(values[i])) Line($"fputs({Expression(values[i])}, stdout);");
                    else Line($"printf(\"%.15g\", (double)({Expression(values[i])}));");
                }
                Line("fputc('\\n', stdout);");
                break;
            case AwkAssignment assignment:
                if (assignment.Name == "NR") throw new FormatException("'NR' is read-only.");
                if (IsString(assignment.Value)) throw new FormatException("AWK variables in this subset hold numeric values only.");
                Line($"{VariableName(assignment.Name)} = (double)({Expression(assignment.Value)});");
                break;
            case AwkIf conditional:
                Line($"if ({Condition(conditional.Condition)})");
                EmitBody(conditional.Then);
                if (conditional.Else is not null)
                {
                    Line("else");
                    EmitBody(conditional.Else);
                }
                break;
            case AwkNext:
                if (!_inRecordRule) throw new FormatException("'next' is only valid inside a record rule.");
                Line("continue;");
                break;
            case AwkBlock block:
                Line("{");
                _indent++;
                EmitStatements(block.Statements, _inRecordRule);
                _indent--;
                Line("}");
                break;
            default:
                throw new InvalidOperationException($"Unsupported AWK statement node: {statement.GetType().Name}.");
        }
    }

    private void EmitBody(AwkStatement statement)
    {
        if (statement is AwkBlock block)
        {
            Line("{");
            _indent++;
            EmitStatements(block.Statements, _inRecordRule);
            _indent--;
            Line("}");
        }
        else
        {
            Line("{");
            _indent++;
            EmitStatement(statement);
            _indent--;
            Line("}");
        }
    }

    private string Expression(AwkExpression expression) => expression switch
    {
        AwkNumber number => number.Value,
        AwkString text => StringLiteral(text.Value),
        AwkVariable variable => VariableName(variable.Name),
        AwkRecord => "__awk_record",
        AwkCall call when call.Name.Equals("KEYBOARD_READ_CHARACTER", StringComparison.OrdinalIgnoreCase) && call.Arguments.Count == 0 => "rb_keyboard_read_character()",
        AwkCall call => $"{call.Name}({string.Join(", ", call.Arguments.Select(Expression))})",
        AwkUnary unary when IsString(unary.Operand) => throw new FormatException("Unary numeric operators cannot be applied to strings or $0."),
        AwkUnary unary => $"({unary.Operator}{Expression(unary.Operand)})",
        AwkBinary { Operator: "==" or "!=" } binary when IsString(binary.Left) && IsString(binary.Right) =>
            $"(strcmp({Expression(binary.Left)}, {Expression(binary.Right)}) {(binary.Operator == "==" ? "==" : "!=")} 0)",
        AwkBinary { Operator: "==" or "!=" } binary when IsString(binary.Left) || IsString(binary.Right) =>
            throw new FormatException("String equality requires two strings (a string literal or $0)."),
        AwkBinary binary when (binary.Operator is "+" or "-" or "*" or "/") && (IsString(binary.Left) || IsString(binary.Right)) =>
            throw new FormatException("Arithmetic operators require numeric values."),
        AwkBinary binary when IsString(binary.Left) || IsString(binary.Right) =>
            throw new FormatException("String values support equality comparisons only."),
        AwkBinary binary => $"({Expression(binary.Left)} {binary.Operator} {Expression(binary.Right)})",
        _ => throw new InvalidOperationException($"Unsupported AWK expression node: {expression.GetType().Name}.")
    };

    private static bool IsString(AwkExpression expression) => expression is AwkString or AwkRecord
        || expression is AwkCall call && StringReturningFunctions.Contains(call.Name);

    private string Condition(AwkExpression expression) => IsString(expression)
        ? $"(*{Expression(expression)} != '\\0')"
        : Expression(expression);

    private void Collect(IReadOnlyList<AwkStatement> statements)
    {
        foreach (AwkStatement statement in statements)
        {
            switch (statement)
            {
                case AwkAssignment assignment:
                    if (assignment.Name != "NR") _variables.Add(assignment.Name);
                    Collect(assignment.Value);
                    break;
                case AwkPrint print:
                    foreach (AwkExpression expression in print.Values) Collect(expression);
                    break;
                case AwkIf conditional:
                    Collect(conditional.Condition);
                    Collect(conditional.Then);
                    if (conditional.Else is not null) Collect(conditional.Else);
                    break;
                case AwkBlock block:
                    Collect(block.Statements);
                    break;
            }
        }
    }

    private void Collect(AwkStatement statement) => Collect([statement]);

    private void Collect(AwkExpression expression)
    {
        switch (expression)
        {
            case AwkVariable variable when variable.Name != "NR": _variables.Add(variable.Name); break;
            case AwkCall call:
                foreach (AwkExpression argument in call.Arguments) Collect(argument);
                break;
            case AwkUnary unary: Collect(unary.Operand); break;
            case AwkBinary binary: Collect(binary.Left); Collect(binary.Right); break;
        }
    }

    private static string VariableName(string name) => name == "NR" ? "__awk_NR" : "__awk_var_" + string.Concat(name.Select(character =>
        character is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' ? character.ToString() : "_" + ((int)character).ToString("X4", CultureInfo.InvariantCulture)));

    private static string StringLiteral(string value) => "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "\\r", StringComparison.Ordinal).Replace("\t", "\\t", StringComparison.Ordinal) + "\"";

    private void Line(string text = "")
    {
        if (text.Length > 0) _output.Append(' ', _indent * 4).Append(text);
        _output.AppendLine();
    }
}
