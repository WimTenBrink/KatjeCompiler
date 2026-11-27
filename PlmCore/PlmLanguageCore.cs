namespace PlmCore;

public sealed class PlmLanguageCore : ILanguageCore
{
    private static readonly string[] Words = ["DECLARE", "BYTE", "ADDRESS", "INTEGER", "INT64", "UINT32", "UINT64", "REAL", "BOOLEAN", "PROCEDURE", "DO", "WHILE", "TO", "BY", "END", "IF", "THEN", "ELSE", "CALL", "RETURN", "PRINT", "READ", "AND", "OR", "NOT", "TRUE", "FALSE", "ARG_COUNT", "ARG", "DATETIME_NOW", "JSON_READ_FILE", "JSON_WRITE_FILE", "JSON_WRITE_STRING_FILE", "JSON_GET_STRING", "JSON_GET_NUMBER", "JSON_GET_BOOLEAN", "JSON_ENCODE_STRING", "CRYPTO_SHA1", "CRYPTO_SHA224", "CRYPTO_SHA256", "CRYPTO_BASE64_ENCODE", "CRYPTO_BASE64_DECODE", "CRYPTO_HEX_ENCODE", "CRYPTO_HEX_DECODE", "CRYPTO_CRC32", "PARSE_INT64", "PARSE_UINT64", "FORMAT_INT64", "FORMAT_UINT64", "PARSE_REAL", "FORMAT_REAL", "PARSE_BOOLEAN", "BOOLEAN_TEXT", "STRING_LENGTH", "STRING_COPY", "STRING_CONCAT", "STRING_EQUALS", "STRING_UTF8_VALID", "REGEX_MATCH", "REGEX_SEARCH", "RANDOM_SEED", "RANDOM_UINT32", "RANDOM_RANGE", "RANDOM_REAL", "HANDLE_CREATE", "HANDLE_COUNT", "HANDLE_CLEAR", "HANDLE_DESTROY", "HANDLE_SET_II", "HANDLE_GET_II", "HANDLE_DELETE_INTEGER", "HANDLE_HAS_INTEGER", "HANDLE_INTEGER_INTEGER"];

    private static readonly SyntaxHighlightingRule[] Rules = [
        new(@"(?i)\b(ARG_COUNT|ARG|DATETIME_NOW|JSON_[A-Z_]+|CRYPTO_[A-Z0-9_]+|PARSE_[A-Z0-9_]+|FORMAT_[A-Z0-9_]+|BOOLEAN_TEXT|STRING_[A-Z_]+|REGEX_[A-Z_]+|RANDOM_[A-Z0-9_]+|HANDLE_[A-Z0-9_]+)\b", SyntaxTokenCategory.Function),
        new(@"(?i)\b(DECLARE|PROCEDURE|DO|WHILE|TO|BY|END|IF|THEN|ELSE|CALL|RETURN|PRINT|READ)\b", SyntaxTokenCategory.Keyword),
        new(@"(?i)\b(BYTE|ADDRESS|INTEGER|INT64|UINT32|UINT64|REAL|BOOLEAN)\b", SyntaxTokenCategory.Type),
        new("\"(?:\\\\.|[^\"\\\\])*\"", SyntaxTokenCategory.String),
        new(@"\b\d+(?:\.\d+)?(?:[Ee][+-]?\d+)?\b", SyntaxTokenCategory.Number),
        new(@"(?s)/\*.*?\*/|//[^\r\n]*", SyntaxTokenCategory.Comment)
    ];

    public string Id => "plm-bounded";
    public string Name => "PL/M (bounded subset)";
    public IReadOnlyList<string> SourceExtensions => [".plm"];
    public IReadOnlyList<string> CompletionWords => Words;
    public IReadOnlyList<SyntaxHighlightingRule> HighlightingRules => Rules;

    public string GenerateC(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new PlmParser(source).Generate();
    }

    public string GetManualMarkdown()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("PlmCore.Manual.md")
            ?? throw new InvalidOperationException("The PL/M manual resource is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}

internal enum PlmTokenKind { Identifier, Number, String, Symbol, End }
internal sealed record PlmToken(PlmTokenKind Kind, string Text, int Line, int Column);
internal sealed record PlmVariable(string Name, string CType, string Format, bool IsArray, int Length);
internal sealed record PlmProcedure(string Name, string Body);

internal sealed class PlmParser
{
    private readonly List<PlmToken> _tokens;
    private readonly Dictionary<string, PlmVariable> _variables = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, PlmProcedure> _procedures = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<PlmToken> _pendingCalls = [];
    private readonly HashSet<string> _runtimePrototypes = new(StringComparer.Ordinal);
    private readonly List<string> _runtimeGlobals = [];
    private int _position;
    private int _temporary;
    private string? _currentProcedure;
    private bool _needsStdio;
    private bool _needsArgs;
    private bool _needsDateTime;
    private bool _needsStdint;
    private bool _hasMain;
    private readonly StringBuilder _mainBody = new();

    public PlmParser(string source) => _tokens = Lex(source);

    public string Generate()
    {
        while (Current.Kind != PlmTokenKind.End)
        {
            if (Is("DECLARE")) ParseDeclaration();
            else if (IsIdentifier() && Peek(1).Text == ":") ParseProcedure();
            else if (Is("DO"))
            {
                _position++;
                _hasMain = true;
                Match(";");
                EmitBlock(_mainBody, ["END"]);
                Expect("END");
                MatchIdentifier();
                Expect(";");
                if (Current.Kind != PlmTokenKind.End) Error(Current, "Only declarations, procedures, and one main DO block are supported at file scope.");
                break;
            }
            else Error(Current, "Expected DECLARE, a procedure definition, or the main DO block.");
        }

        if (!_hasMain) Error(Current, "A main DO ... END block is required.");
        foreach (PlmToken call in _pendingCalls)
            if (!_procedures.ContainsKey(Normalize(call.Text))) Error(call, $"Procedure '{call.Text}' is not declared.");
        var c = new StringBuilder();
        if (_needsStdio) c.AppendLine("#include <stdio.h>");
        if (_variables.Count != 0 || _needsStdint) c.AppendLine("#include <stdint.h>");
        if (_needsStdio || _runtimePrototypes.Count != 0 || _runtimeGlobals.Any(value => value.StartsWith("size_t ", StringComparison.Ordinal))) c.AppendLine("#include <stddef.h>");
        if (_needsStdio) c.AppendLine("static void rb_console_write_text(const char *text);\nstatic void rb_console_write_number(double value);\nstatic void rb_console_newline(void);\nstatic int rb_console_read_line(char *buffer, size_t capacity);\nstatic int rb_console_read_number(double *value);");
        if (_needsArgs) c.AppendLine("static int rb_args_count(void);\nstatic const char *rb_args_get(int index);");
        if (_needsDateTime) c.AppendLine("static double rb_datetime_now(void);");
        foreach (string prototype in _runtimePrototypes.OrderBy(value => value, StringComparer.Ordinal)) c.AppendLine("static " + prototype);
        if (_variables.Count != 0 || _needsArgs || _needsDateTime || _needsStdio || _runtimePrototypes.Count != 0) c.AppendLine();
        foreach (PlmVariable variable in _variables.Values)
            c.Append(variable.CType).Append(' ').Append(variable.Name)
                .Append(variable.IsArray ? $"[{variable.Length}]" : string.Empty).AppendLine(";");
        if (_variables.Count != 0) c.AppendLine();
        foreach (string global in _runtimeGlobals) c.AppendLine(global);
        if (_runtimeGlobals.Count != 0) c.AppendLine();
        foreach (PlmProcedure procedure in _procedures.Values) c.Append("static void ").Append(procedure.Name).AppendLine("(void);");
        if (_procedures.Count != 0) c.AppendLine();
        foreach (PlmProcedure procedure in _procedures.Values)
            c.Append("static void ").Append(procedure.Name).AppendLine("(void)").AppendLine("{")
                .Append(procedure.Body).AppendLine("}").AppendLine();
        c.AppendLine("int main(void)").AppendLine("{").Append(_mainBody).AppendLine("    return 0;").AppendLine("}");
        return c.ToString().Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", Environment.NewLine, StringComparison.Ordinal);
    }

    private void ParseDeclaration()
    {
        Expect("DECLARE");
        var names = new List<(PlmToken Token, int Length)>();
        do
        {
            PlmToken name = ExpectIdentifier();
            int length = 0;
            if (Match("("))
            {
                PlmToken size = ExpectNumber();
                if (!int.TryParse(size.Text, NumberStyles.None, CultureInfo.InvariantCulture, out length) || length < 1 || length > 1_000_000)
                    Error(size, "Array sizes must be integer constants from 1 to 1000000.");
                Expect(")");
            }
            names.Add((name, length));
        } while (Match(","));
        PlmToken type = ExpectIdentifier();
        (string cType, string format) = type.Text.ToUpperInvariant() switch
        {
            "BYTE" => ("uint8_t", "%u"),
            "ADDRESS" => ("uintptr_t", "%llu"),
            "INTEGER" or "BOOLEAN" => ("int32_t", "%d"),
            "INT64" => ("int64_t", "%lld"),
            "UINT32" => ("uint32_t", "%u"),
            "UINT64" => ("uint64_t", "%llu"),
            "REAL" => ("double", "%.17g"),
            _ => throw Syntax(type, $"Unsupported declaration type '{type.Text}'. Supported types are BYTE, ADDRESS, INTEGER, INT64, UINT32, UINT64, BOOLEAN, and REAL.")
        };
        Expect(";");
        foreach ((PlmToken token, int length) in names)
        {
            string name = Normalize(token.Text);
            if (_variables.ContainsKey(name) || _procedures.ContainsKey(name)) Error(token, $"'{token.Text}' is already declared.");
            _variables.Add(name, new PlmVariable(name, cType, format, length != 0, length));
        }
    }

    private void ParseProcedure()
    {
        PlmToken label = ExpectIdentifier();
        string name = Normalize(label.Text);
        Expect(":");
        Expect("PROCEDURE");
        if (Match("("))
        {
            if (!Match(")")) Error(Current, "Procedure parameters are outside this subset; declare globals and use zero-argument procedures.");
        }
        Expect(";");
        if (_procedures.ContainsKey(name) || _variables.ContainsKey(name)) Error(label, $"'{label.Text}' is already declared.");
        _currentProcedure = name;
        var body = new StringBuilder();
        EmitBlock(body, ["END"]);
        Expect("END");
        if (IsIdentifier())
        {
            PlmToken endName = ExpectIdentifier();
            if (!endName.Text.Equals(label.Text, StringComparison.OrdinalIgnoreCase)) Error(endName, "Procedure end label does not match its declaration.");
        }
        Expect(";");
        _currentProcedure = null;
        _procedures.Add(name, new PlmProcedure(name, body.ToString()));
    }

    private void EmitBlock(StringBuilder output, string[] stops)
    {
        while (Current.Kind != PlmTokenKind.End && !stops.Any(Is))
        {
            if (Is("DECLARE")) Error(Current, "Declarations are supported only at file scope in this subset.");
            EmitStatement(output);
        }
    }

    private void EmitStatement(StringBuilder output)
    {
        if (Match("IF"))
        {
            string condition = ParseExpression();
            Expect("THEN");
            output.Append("    if (").Append(condition).AppendLine(") {");
            var yes = new StringBuilder(); EmitBlock(yes, ["ELSE", "END"]); output.Append(Indent(yes, 1));
            if (Match("ELSE"))
            {
                output.AppendLine("    } else {");
                var no = new StringBuilder(); EmitBlock(no, ["END"]); output.Append(Indent(no, 1));
            }
            Expect("END"); Expect(";"); output.AppendLine("    }");
            return;
        }
        if (Match("DO"))
        {
            if (Match("WHILE"))
            {
                string condition = ParseExpression(); Expect(";");
                output.Append("    while (").Append(condition).AppendLine(") {");
                var body = new StringBuilder(); EmitBlock(body, ["END"]); output.Append(Indent(body, 1));
                Expect("END"); Expect(";"); output.AppendLine("    }");
                return;
            }
            if (IsIdentifier() && Peek(1).Text == "=")
            {
                PlmToken token = ExpectIdentifier(); PlmVariable variable = GetVariable(token);
                if (variable.IsArray || variable.CType != "int32_t") Error(token, "A range-loop control variable must be a scalar INTEGER.");
                Expect("="); string first = ParseExpression(); Expect("TO"); string last = ParseExpression();
                string step = Match("BY") ? ParseExpression() : "1"; Expect(";");
                int n = ++_temporary; string limit = $"_plm_limit{n}"; string stride = $"_plm_step{n}";
                output.Append("    { int64_t ").Append(limit).Append(" = (int64_t)(").Append(last).Append("); int64_t ").Append(stride).Append(" = (int64_t)(").Append(step).AppendLine(");")
                    .Append("        for (").Append(variable.Name).Append(" = (int32_t)(").Append(first).Append("); ").Append(stride).Append(" != 0 && (").Append(stride).Append(" > 0 ? (int64_t)").Append(variable.Name).Append(" <= ").Append(limit).Append(" : (int64_t)").Append(variable.Name).Append(" >= ").Append(limit).Append("); ").Append(variable.Name).Append(" += (int32_t)").Append(stride).AppendLine(") {");
                var body = new StringBuilder(); EmitBlock(body, ["END"]); output.Append(Indent(body, 2));
                Expect("END"); Expect(";"); output.AppendLine("        }").AppendLine("    }");
                return;
            }
            if (Match(";"))
            {
                output.AppendLine("    {"); var body = new StringBuilder(); EmitBlock(body, ["END"]); output.Append(Indent(body, 1));
                Expect("END"); Expect(";"); output.AppendLine("    }"); return;
            }
            Error(Current, "Supported DO forms are DO; ... END;, DO WHILE condition; ... END;, and DO variable = start TO limit [BY step]; ... END;.");
        }
        if (Match("CALL"))
        {
            PlmToken target = ExpectIdentifier(); string name = Normalize(target.Text);
            _pendingCalls.Add(target);
            if (Match("(")) { if (!Match(")")) Error(Current, "Procedure calls in this subset take no arguments."); }
            Expect(";"); output.Append("    ").Append(name).AppendLine("();"); return;
        }
        if (Match("RETURN"))
        {
            if (Current.Text != ";") Error(Current, "RETURN values are not supported; procedures return implicitly.");
            Expect(";"); output.AppendLine(_currentProcedure is null ? "    return 0;" : "    return;"); return;
        }
        if (Match("PRINT")) { EmitIo(output, true); return; }
        if (Match("READ")) { EmitIo(output, false); return; }
        if (IsIdentifier())
        {
            PlmToken target = ExpectIdentifier(); PlmVariable variable = GetVariable(target); string index = string.Empty;
            if (Match("(")) { if (!variable.IsArray) Error(target, "Only array variables may be indexed."); index = "[" + ParseExpression() + "]"; Expect(")"); }
            else if (variable.IsArray) Error(target, "An array must be indexed when used as a scalar.");
            if (!Match(":=") && !Match("=")) Error(Current, "Expected assignment operator ':=' or '='.");
            string expression = ParseExpression(); Expect(";");
            output.Append("    ").Append(variable.Name).Append(index).Append(" = (").Append(variable.CType).Append(")(").Append(expression).AppendLine(");"); return;
        }
        Error(Current, $"Unsupported statement starting with '{Current.Text}'.");
    }

    private void EmitIo(StringBuilder output, bool write)
    {
        PlmToken start = Previous; Expect("(");
        var items = new List<(string Expression, PlmVariable? Variable, bool Text)>();
        do
        {
            if (!write)
            {
                PlmToken target = ExpectIdentifier(); PlmVariable variable = GetVariable(target);
                if (variable.IsArray && variable.CType != "uint8_t") Error(target, "READ targets must be scalar variables or BYTE arrays.");
                items.Add((variable.Name, variable, variable.IsArray));
            }
            else if (Current.Kind == PlmTokenKind.String) { items.Add((Take().Text, null, true)); }
            else if (IsIdentifier() && _variables.TryGetValue(Normalize(Current.Text), out PlmVariable? textBuffer) && textBuffer.IsArray && textBuffer.CType == "uint8_t")
            {
                Take(); items.Add(("(const char*)" + textBuffer.Name, null, true));
            }
            else if (IsIdentifier() && _variables.TryGetValue(Normalize(Current.Text), out PlmVariable? scalar) && !scalar.IsArray)
            {
                Take(); items.Add((scalar.Name, scalar, false));
            }
            else if (Is("ARG") && Peek(1).Text == "(")
            {
                _position++; Expect("("); string index = ParseExpression(); Expect(")");
                _needsArgs = true; items.Add(("rb_args_get((int)(" + index + "))", null, true));
            }
            else if (Is("BOOLEAN_TEXT") && Peek(1).Text == "(")
                items.Add((ParseRuntimeIntrinsic(Take()), null, true));
            else { string expression = ParseExpression(); items.Add((expression, null, false)); }
        } while (Match(","));
        Expect(")"); Expect(";");
        if (write)
        {
            _needsStdio = true;
            foreach ((string expression, PlmVariable? variable, bool text) in items)
            {
                if (text) output.Append("    rb_console_write_text(").Append(expression).AppendLine(");");
                else output.Append("    rb_console_write_number((double)(").Append(expression).AppendLine("));");
            }
            output.AppendLine("    rb_console_newline();");
        }
        else
        {
            _needsStdio = true;
            foreach ((string expression, PlmVariable? variable, bool text) in items)
            {
                int input = ++_temporary;
                if (text)
                    output.Append("    if (!rb_console_read_line((char*)").Append(expression).Append(", sizeof ").Append(expression).Append(") ) ").Append(expression).AppendLine("[0] = 0;");
                else
                    output.Append("    { double _plm_input").Append(input).Append(" = 0.0; if (rb_console_read_number(&_plm_input").Append(input).Append(")) ").Append(expression).Append(" = (").Append(variable!.CType).Append(")_plm_input").Append(input).AppendLine("; }");
            }
        }
        _ = start;
    }

    private string ParseRuntimeIntrinsic(PlmToken name)
    {
        string intrinsic = name.Text.ToUpperInvariant();
        if (intrinsic.StartsWith("HANDLE_", StringComparison.Ordinal))
        {
            int arity = intrinsic switch
            {
                "HANDLE_CREATE" => 1,
                "HANDLE_COUNT" or "HANDLE_CLEAR" or "HANDLE_DESTROY" => 1,
                "HANDLE_SET_II" => 3,
                "HANDLE_GET_II" or "HANDLE_DELETE_INTEGER" or "HANDLE_HAS_INTEGER" => 2,
                _ => throw Syntax(name, $"Unsupported HandleCore intrinsic '{name.Text}'.")
            };
            Expect("(");
            var arguments = new List<string>(arity);
            for (int i = 0; i < arity; i++)
            {
                if (i > 0) Expect(",");
                arguments.Add(ParseExpression());
            }
            Expect(")");
            return $"rb_{intrinsic.ToLowerInvariant()}({string.Join(",", arguments)})";
        }
        Expect("(");
        if (intrinsic is "RANDOM_SEED" or "RANDOM_UINT32" or "RANDOM_RANGE" or "RANDOM_REAL")
        {
            string first = intrinsic == "RANDOM_UINT32" || intrinsic == "RANDOM_REAL" ? string.Empty : ParseExpression();
            string second = string.Empty;
            if (intrinsic == "RANDOM_RANGE") { Expect(","); second = ParseExpression(); }
            Expect(")");
            _needsStdint = true;
            string helper = intrinsic switch { "RANDOM_SEED" => "rb_random_seed", "RANDOM_UINT32" => "rb_random_u32", "RANDOM_RANGE" => "rb_random_range", _ => "rb_random_real" };
            _runtimePrototypes.Add("int rb_random_seed(uint64_t);"); _runtimePrototypes.Add("uint32_t rb_random_u32(void);");
            _runtimePrototypes.Add("int32_t rb_random_range(int32_t,int32_t);"); _runtimePrototypes.Add("double rb_random_real(void);");
            return intrinsic switch
            {
                "RANDOM_SEED" => $"{helper}((uint64_t)({first}))",
                "RANDOM_RANGE" => $"{helper}((int32_t)({first}),(int32_t)({second}))",
                _ => $"{helper}()"
            };
        }
        if (intrinsic is "PARSE_INT64" or "PARSE_UINT64" or "PARSE_REAL" or "PARSE_BOOLEAN")
        {
            string text = ReadTextPointer(); Expect(","); PlmToken target = ExpectIdentifier(); PlmVariable variable = GetVariable(target);
            string type = intrinsic switch { "PARSE_INT64" => "int64_t", "PARSE_UINT64" => "uint64_t", "PARSE_REAL" => "double", _ => "int32_t" };
            if (variable.IsArray || variable.CType != type) Error(target, $"{intrinsic} requires a scalar {type} output variable.");
            Expect(")");
            string helper = intrinsic switch { "PARSE_INT64" => "rb_integer_parse_i64", "PARSE_UINT64" => "rb_integer_parse_u64", "PARSE_REAL" => "rb_float_parse", _ => "rb_boolean_parse" };
            string prototype = intrinsic switch { "PARSE_INT64" => "int rb_integer_parse_i64(const char*,int64_t*);", "PARSE_UINT64" => "int rb_integer_parse_u64(const char*,uint64_t*);", "PARSE_REAL" => "int rb_float_parse(const char*,double*);", _ => "int rb_boolean_parse(const char*,int*);" };
            _needsStdint |= intrinsic is "PARSE_INT64" or "PARSE_UINT64"; _runtimePrototypes.Add(prototype);
            return $"{helper}({text},&{variable.Name})";
        }
        if (intrinsic is "FORMAT_INT64" or "FORMAT_UINT64" or "FORMAT_REAL")
        {
            string value = ParseExpression(); Expect(",");
            string? precision = intrinsic == "FORMAT_REAL" ? ParseExpression() : null;
            if (precision is not null) Expect(",");
            string buffer = ReadByteBuffer(); Expect(","); string capacity = ParseExpression(); Expect(")");
            string helper = intrinsic switch { "FORMAT_INT64" => "rb_integer_format_i64", "FORMAT_UINT64" => "rb_integer_format_u64", _ => "rb_float_format" };
            string prototype = intrinsic switch { "FORMAT_INT64" => "int rb_integer_format_i64(int64_t,char*,size_t);", "FORMAT_UINT64" => "int rb_integer_format_u64(uint64_t,char*,size_t);", _ => "int rb_float_format(double,int,char*,size_t);" };
            _needsStdint |= intrinsic is "FORMAT_INT64" or "FORMAT_UINT64"; _runtimePrototypes.Add(prototype);
            return intrinsic == "FORMAT_REAL" ? $"{helper}((double)({value}),(int)({precision}),{buffer},(size_t)({capacity}))" : $"{helper}({value},{buffer},(size_t)({capacity}))";
        }
        if (intrinsic == "BOOLEAN_TEXT")
        {
            string value = ParseExpression(); Expect(")"); _runtimePrototypes.Add("const char *rb_boolean_format(int);"); return $"rb_boolean_format((int)({value}))";
        }
        if (intrinsic == "STRING_LENGTH")
        {
            string text = ReadTextPointer(); Expect(")"); _runtimePrototypes.Add("size_t rb_string_length(const char*);"); return $"rb_string_length({text})";
        }
        if (intrinsic == "STRING_UTF8_VALID")
        {
            string text = ReadTextPointer(); Expect(")"); _runtimePrototypes.Add("int rb_string_utf8_valid(const char*);"); return $"rb_string_utf8_valid({text})";
        }
        if (intrinsic is "STRING_COPY" or "STRING_CONCAT")
        {
            string output = ReadByteBuffer(); Expect(","); string capacity = ParseExpression(); Expect(",");
            string left = ReadTextPointer(); string arguments;
            if (intrinsic == "STRING_CONCAT") { Expect(","); string right = ReadTextPointer(); arguments = $"{left},{right}"; }
            else arguments = left;
            Expect(")"); string helper = intrinsic == "STRING_COPY" ? "rb_string_copy" : "rb_string_concat";
            string prototype = intrinsic == "STRING_COPY" ? "int rb_string_copy(char*,size_t,const char*);" : "int rb_string_concat(char*,size_t,const char*,const char*);";
            _runtimePrototypes.Add(prototype); return $"{helper}({output},(size_t)({capacity}),{arguments})";
        }
        if (intrinsic == "STRING_EQUALS" || intrinsic is "REGEX_MATCH" or "REGEX_SEARCH")
        {
            string left = ReadTextPointer(); Expect(","); string right = ReadTextPointer(); Expect(")");
            string helper = intrinsic switch { "STRING_EQUALS" => "rb_string_equals", "REGEX_MATCH" => "rb_regex_match", _ => "rb_regex_search" };
            string prototype = intrinsic switch { "STRING_EQUALS" => "int rb_string_equals(const char*,const char*);", "REGEX_MATCH" => "int rb_regex_match(const char*,const char*);", _ => "int rb_regex_search(const char*,const char*);" };
            _runtimePrototypes.Add(prototype); return $"{helper}({left},{right})";
        }
        if (intrinsic == "JSON_READ_FILE")
        {
            string path = ReadTextPointer(); Expect(","); string output = ReadByteBuffer(); Expect(","); string capacity = ParseExpression(); Expect(")");
            _runtimePrototypes.Add("int rb_json_read_file(const char*,char*,size_t);"); return $"rb_json_read_file({path},{output},(size_t)({capacity}))";
        }
        if (intrinsic == "JSON_WRITE_FILE")
        {
            string path = ReadTextPointer(); Expect(","); string json = ReadTextPointer(); Expect(")");
            _runtimePrototypes.Add("int rb_json_write_file(const char*,const char*);"); return $"rb_json_write_file({path},{json})";
        }
        if (intrinsic == "JSON_WRITE_STRING_FILE")
        {
            string path = ReadTextPointer(); Expect(","); string key = ReadTextPointer(); Expect(","); string value = ReadTextPointer(); Expect(")");
            _runtimePrototypes.Add("int rb_json_write_string_file(const char*,const char*,const char*);"); return $"rb_json_write_string_file({path},{key},{value})";
        }
        if (intrinsic == "JSON_GET_STRING")
        {
            string json = ReadTextPointer(); Expect(","); string key = ReadTextPointer(); Expect(","); string output = ReadByteBuffer(); Expect(","); string capacity = ParseExpression(); Expect(")");
            _runtimePrototypes.Add("int rb_json_get_string(const char*,const char*,char*,size_t);"); return $"rb_json_get_string({json},{key},{output},(size_t)({capacity}))";
        }
        if (intrinsic == "JSON_GET_NUMBER" || intrinsic == "JSON_GET_BOOLEAN")
        {
            string json = ReadTextPointer(); Expect(","); string key = ReadTextPointer(); Expect(","); PlmToken target = ExpectIdentifier(); PlmVariable variable = GetVariable(target);
            string helper = intrinsic == "JSON_GET_NUMBER" ? "rb_json_get_number" : "rb_json_get_boolean";
            string type = intrinsic == "JSON_GET_NUMBER" ? "double" : "int";
            if (variable.IsArray || intrinsic == "JSON_GET_NUMBER" && variable.CType is not ("double" or "int32_t") || intrinsic == "JSON_GET_BOOLEAN" && variable.CType is not ("int32_t" or "uint8_t"))
                Error(target, intrinsic == "JSON_GET_NUMBER" ? "JSON_GET_NUMBER target must be a scalar REAL or INTEGER." : "JSON_GET_BOOLEAN target must be a scalar INTEGER or BYTE.");
            Expect(")"); int id = ++_temporary; string temporary = "plm_json_value_" + id; string status = "plm_json_status_" + id;
            _runtimeGlobals.Add(type + " " + temporary + ";"); _runtimeGlobals.Add("int " + status + ";");
            _runtimePrototypes.Add(intrinsic == "JSON_GET_NUMBER" ? "int rb_json_get_number(const char*,const char*,double*);" : "int rb_json_get_boolean(const char*,const char*,int*);");
            return $"(({status} = 0), ({temporary} = 0), ({status} = {helper}({json},{key},&{temporary})), ({variable.Name} = ({variable.CType}){temporary}), {status})";
        }
        if (intrinsic == "JSON_ENCODE_STRING")
        {
            string input = ReadTextPointer(); Expect(","); string output = ReadByteBuffer(); Expect(","); string capacity = ParseExpression(); Expect(")");
            _runtimePrototypes.Add("int rb_json_encode_string(const char*,char*,size_t);"); return $"rb_json_encode_string({input},{output},(size_t)({capacity}))";
        }
        if (intrinsic is "CRYPTO_SHA1" or "CRYPTO_SHA224" or "CRYPTO_SHA256")
        {
            string input = ReadBytePointer(); Expect(","); string length = ParseExpression(); Expect(","); string output = ReadByteBuffer(); Expect(","); string capacity = ParseExpression(); Expect(")");
            string helper = intrinsic switch { "CRYPTO_SHA1" => "rb_crypto_sha1", "CRYPTO_SHA224" => "rb_crypto_sha224", _ => "rb_crypto_sha256" };
            _runtimePrototypes.Add($"int {helper}(const unsigned char*,size_t,char*,size_t);"); return $"{helper}({input},(size_t)({length}),{output},(size_t)({capacity}))";
        }
        if (intrinsic is "CRYPTO_BASE64_ENCODE" or "CRYPTO_HEX_ENCODE")
        {
            string input = ReadBytePointer(); Expect(","); string length = ParseExpression(); Expect(","); string output = ReadByteBuffer(); Expect(","); string capacity = ParseExpression(); Expect(")");
            string helper = intrinsic == "CRYPTO_BASE64_ENCODE" ? "rb_crypto_base64_encode" : "rb_crypto_hex_encode";
            _runtimePrototypes.Add($"int {helper}(const unsigned char*,size_t,char*,size_t);"); return $"{helper}({input},(size_t)({length}),{output},(size_t)({capacity}))";
        }
        if (intrinsic is "CRYPTO_BASE64_DECODE" or "CRYPTO_HEX_DECODE")
        {
            string input = ReadTextPointer(); Expect(","); string output = ReadByteBuffer(); Expect(","); string capacity = ParseExpression(); Expect(","); PlmToken target = ExpectIdentifier(); PlmVariable variable = GetVariable(target);
            if (variable.IsArray || variable.CType is not ("int32_t" or "uintptr_t")) Error(target, "Decode output-length target must be a scalar INTEGER or ADDRESS.");
            Expect(")"); int id = ++_temporary; string size = "plm_crypto_size_" + id; string status = "plm_crypto_status_" + id;
            _runtimeGlobals.Add("size_t " + size + ";"); _runtimeGlobals.Add("int " + status + ";");
            string helper = intrinsic == "CRYPTO_BASE64_DECODE" ? "rb_crypto_base64_decode" : "rb_crypto_hex_decode";
            _runtimePrototypes.Add($"int {helper}(const char*,unsigned char*,size_t,size_t*);");
            return $"(({size} = 0), ({status} = {helper}({input},(unsigned char*)({output}),(size_t)({capacity}),&{size})), ({variable.Name} = ({variable.CType}){size}), {status})";
        }
        if (intrinsic == "CRYPTO_CRC32")
        {
            string input = ReadBytePointer(); Expect(","); string length = ParseExpression(); Expect(")");
            _needsStdint = true; _runtimePrototypes.Add("uint32_t rb_crypto_crc32(const unsigned char*,size_t);"); return $"rb_crypto_crc32({input},(size_t)({length}))";
        }
        Error(name, $"Unsupported JSON/Crypto intrinsic '{name.Text}'."); return string.Empty;
    }

    private string ReadTextPointer()
    {
        if (Current.Kind == PlmTokenKind.String) return Take().Text;
        if (Is("BOOLEAN_TEXT") && Peek(1).Text == "(") return ParseRuntimeIntrinsic(Take());
        PlmToken token = ExpectIdentifier(); PlmVariable variable = GetVariable(token);
        if (!variable.IsArray || variable.CType != "uint8_t") Error(token, "Text arguments must be string literals or BYTE arrays.");
        return "(const char*)" + variable.Name;
    }

    private string ReadBytePointer()
    {
        if (Current.Kind == PlmTokenKind.String) return "(const unsigned char*)" + Take().Text;
        PlmToken token = ExpectIdentifier(); PlmVariable variable = GetVariable(token);
        if (!variable.IsArray || variable.CType != "uint8_t") Error(token, "Byte input arguments must be BYTE arrays or string literals.");
        return "(const unsigned char*)" + variable.Name;
    }

    private string ReadByteBuffer()
    {
        PlmToken token = ExpectIdentifier(); PlmVariable variable = GetVariable(token);
        if (!variable.IsArray || variable.CType != "uint8_t") Error(token, "Output buffers must be declared BYTE arrays.");
        return "(char*)" + variable.Name;
    }

    private static bool IsRuntimeIntrinsic(string name) => name.StartsWith("JSON_", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("CRYPTO_", StringComparison.OrdinalIgnoreCase)
        || name.ToUpperInvariant() is "HANDLE_CREATE" or "HANDLE_COUNT" or "HANDLE_CLEAR" or "HANDLE_DESTROY"
            or "HANDLE_SET_II" or "HANDLE_GET_II" or "HANDLE_DELETE_INTEGER" or "HANDLE_HAS_INTEGER"
            or "PARSE_INT64" or "PARSE_UINT64" or "FORMAT_INT64" or "FORMAT_UINT64"
            or "PARSE_REAL" or "FORMAT_REAL" or "PARSE_BOOLEAN" or "BOOLEAN_TEXT"
            or "STRING_LENGTH" or "STRING_COPY" or "STRING_CONCAT" or "STRING_EQUALS" or "STRING_UTF8_VALID" or "REGEX_MATCH" or "REGEX_SEARCH"
            or "RANDOM_SEED" or "RANDOM_UINT32" or "RANDOM_RANGE" or "RANDOM_REAL";

    private string ParseExpression(int minimumPrecedence = 0)
    {
        string left = string.Empty;
        PlmToken token = Take();
        if (token.Kind == PlmTokenKind.Number) left = NormalizeNumber(token);
        else if (token.Kind == PlmTokenKind.String) Error(token, "String values are accepted only as PRINT literals.");
        else if (token.Text == "(") { left = "(" + ParseExpression() + ")"; Expect(")"); }
        else if (IsWord(token, "NOT") || token.Text is "+" or "-") left = (IsWord(token, "NOT") ? "!" : token.Text) + "(" + ParseExpression(7) + ")";
        else if (token.Kind == PlmTokenKind.Identifier)
        {
            if (IsRuntimeIntrinsic(token.Text)) left = ParseRuntimeIntrinsic(token);
            else if (IsWord(token, "ARG_COUNT")) { Expect("("); Expect(")"); _needsArgs = true; left = "rb_args_count()"; }
            else if (IsWord(token, "DATETIME_NOW")) { Expect("("); Expect(")"); _needsDateTime = true; left = "rb_datetime_now()"; }
            else if (IsWord(token, "ARG")) Error(token, "ARG(index) returns text and is supported as a PRINT item only.");
            else if (IsWord(token, "TRUE")) left = "1";
            else if (IsWord(token, "FALSE")) left = "0";
            else if (IsWord(token, "HANDLE_INTEGER_INTEGER")) left = "4";
            else
            {
                PlmVariable variable = GetVariable(token);
                if (Match("("))
                {
                    if (!variable.IsArray) Error(token, "Only array variables may be indexed.");
                    left = variable.Name + "[(" + ParseExpression() + ")]"; Expect(")");
                }
                else
                {
                    if (variable.IsArray) Error(token, "An array must be indexed when used as a scalar.");
                    left = variable.Name;
                }
            }
        }
        else Error(token, $"Expected an expression; found '{token.Text}'.");

        while (TryOperator(Current, out string op, out int precedence) && precedence >= minimumPrecedence)
        {
            Take();
            string right = ParseExpression(precedence + 1);
            left = "(" + left + " " + op + " " + right + ")";
        }
        return left;
    }

    private static bool TryOperator(PlmToken token, out string op, out int precedence)
    {
        (op, precedence) = token.Text.ToUpperInvariant() switch
        {
            "OR" => ("||", 1), "AND" => ("&&", 2), "=" => ("==", 3), "==" => ("==", 3), "<>" => ("!=", 3), "!=" => ("!=", 3), "<" => ("<", 3), "<=" => ("<=", 3), ">" => (">", 3), ">=" => (">=", 3), "+" => ("+", 4), "-" => ("-", 4), "*" => ("*", 5), "/" => ("/", 5), _ => (string.Empty, -1)
        };
        return precedence >= 0;
    }

    private PlmVariable GetVariable(PlmToken token) => _variables.TryGetValue(Normalize(token.Text), out PlmVariable? variable)
        ? variable : throw Syntax(token, $"Variable '{token.Text}' is not declared.");
    private static string Normalize(string name) => "plm_" + Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9_]", "_");
    private static string NormalizeNumber(PlmToken token) => token.Text.Contains('.') || token.Text.Contains('e', StringComparison.OrdinalIgnoreCase) ? token.Text : token.Text;
    private static string Indent(StringBuilder text, int levels)
    {
        string prefix = new(' ', levels * 4); var result = new StringBuilder();
        foreach (string line in text.ToString().Split('\n')) if (line.Length != 0) result.Append(prefix).AppendLine(line.TrimEnd('\r'));
        return result.ToString();
    }

    private static List<PlmToken> Lex(string source)
    {
        var result = new List<PlmToken>(); int i = 0, line = 1, column = 1;
        while (i < source.Length)
        {
            char ch = source[i];
            if (char.IsWhiteSpace(ch)) { Advance(ch); continue; }
            if (ch == '/' && i + 1 < source.Length && source[i + 1] == '/') { while (i < source.Length && source[i] is not '\r' and not '\n') Advance(source[i]); continue; }
            if (ch == '/' && i + 1 < source.Length && source[i + 1] == '*')
            {
                int startLine = line, startColumn = column; Advance('/'); Advance('*'); bool closed = false;
                while (i < source.Length) { if (source[i] == '*' && i + 1 < source.Length && source[i + 1] == '/') { Advance('*'); Advance('/'); closed = true; break; } Advance(source[i]); }
                if (!closed) throw Syntax(new PlmToken(PlmTokenKind.End, string.Empty, startLine, startColumn), "Unterminated block comment.");
                continue;
            }
            int tokenLine = line, tokenColumn = column, start = i;
            if (char.IsLetter(ch) || ch == '_') { Advance(ch); while (i < source.Length && (char.IsLetterOrDigit(source[i]) || source[i] == '_')) Advance(source[i]); result.Add(new(PlmTokenKind.Identifier, source[start..i], tokenLine, tokenColumn)); continue; }
            if (char.IsDigit(ch)) { Advance(ch); while (i < source.Length && (char.IsDigit(source[i]) || source[i] == '.' && i + 1 < source.Length && char.IsDigit(source[i + 1]))) Advance(source[i]); if (i < source.Length && source[i] is 'e' or 'E') { Advance(source[i]); if (i < source.Length && source[i] is '+' or '-') Advance(source[i]); while (i < source.Length && char.IsDigit(source[i])) Advance(source[i]); } result.Add(new(PlmTokenKind.Number, source[start..i], tokenLine, tokenColumn)); continue; }
            if (ch == '"')
            {
                Advance(ch); bool closed = false;
                while (i < source.Length) { if (source[i] == '"') { Advance('"'); if (i < source.Length && source[i] == '"') { Advance('"'); continue; } closed = true; break; } if (source[i] == '\\' && i + 1 < source.Length) { Advance(source[i]); Advance(source[i]); } else Advance(source[i]); }
                if (!closed) throw Syntax(new PlmToken(PlmTokenKind.String, string.Empty, tokenLine, tokenColumn), "Unterminated string literal.");
                string value = source[start..i]; result.Add(new(PlmTokenKind.String, "\"" + value[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal).Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"", tokenLine, tokenColumn)); continue;
            }
            string symbol = i + 1 < source.Length ? source.Substring(i, 2) : string.Empty;
            if (symbol is ":=" or "<>" or "<=" or ">=" or "==" or "!=") { Advance(source[i]); Advance(source[i]); result.Add(new(PlmTokenKind.Symbol, symbol, tokenLine, tokenColumn)); continue; }
            if (";:,()[]=+-*/<>".Contains(ch, StringComparison.Ordinal)) { Advance(ch); result.Add(new(PlmTokenKind.Symbol, ch.ToString(), tokenLine, tokenColumn)); continue; }
            throw Syntax(new PlmToken(PlmTokenKind.Symbol, ch.ToString(), tokenLine, tokenColumn), $"Unsupported character '{ch}'.");
        }
        result.Add(new(PlmTokenKind.End, "<end>", line, column)); return result;
        void Advance(char c) { i++; if (c == '\n') { line++; column = 1; } else if (c != '\r') column++; }
    }

    private PlmToken Current => _tokens[Math.Min(_position, _tokens.Count - 1)];
    private PlmToken Previous => _tokens[Math.Max(0, _position - 1)];
    private PlmToken Peek(int offset) => _tokens[Math.Min(_position + offset, _tokens.Count - 1)];
    private PlmToken Take() => _tokens[_position++];
    private bool Is(string value) => Current.Text.Equals(value, StringComparison.OrdinalIgnoreCase);
    private bool IsIdentifier() => Current.Kind == PlmTokenKind.Identifier;
    private static bool IsWord(PlmToken token, string value) => token.Text.Equals(value, StringComparison.OrdinalIgnoreCase);
    private bool Match(string value) { if (!Is(value)) return false; _position++; return true; }
    private PlmToken ExpectIdentifier() { if (!IsIdentifier()) Error(Current, "Expected an identifier."); return Take(); }
    private PlmToken ExpectNumber() { if (Current.Kind != PlmTokenKind.Number) Error(Current, "Expected an integer array size."); return Take(); }
    private void MatchIdentifier() { if (IsIdentifier()) _position++; }
    private void Expect(string value) { if (!Match(value)) Error(Current, $"Expected '{value}', found '{Current.Text}'."); }
    private static void Error(PlmToken token, string message) => throw Syntax(token, message);
    private static LanguageSyntaxException Syntax(PlmToken token, string message) => new(new LanguageDiagnostic(message, token.Line, token.Column));
}
