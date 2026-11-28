namespace Modula2Core;

public sealed class Modula2LanguageCore : ILanguageCore
{
    private static readonly string[] Words = ["MODULE", "IMPORT", "CONST", "TYPE", "RECORD", "ARRAY", "OF", "VAR", "PROCEDURE", "BEGIN", "END", "IF", "THEN", "ELSIF", "ELSE", "CASE", "WHILE", "DO", "REPEAT", "UNTIL", "FOR", "TO", "BY", "LOOP", "EXIT", "TRUE", "FALSE", "InOut", "RealInOut", "MathLib0", "ARG_COUNT", "ReadString", "ARG", "DATETIME_NOW", "DATETIME_FORMAT_VALUE", "JSON_READ_FILE", "JSON_WRITE_FILE", "JSON_WRITE_STRING_FILE", "JSON_GET_STRING", "JSON_GET_NUMBER", "JSON_GET_BOOLEAN", "JSON_ENCODE_STRING", "CRYPTO_SHA1", "CRYPTO_SHA224", "CRYPTO_SHA256", "CRYPTO_BASE64_ENCODE", "CRYPTO_BASE64_DECODE", "CRYPTO_HEX_ENCODE", "CRYPTO_HEX_DECODE", "CRYPTO_CRC32", "INTEGER64", "CARDINAL64", "PARSE_INT64", "PARSE_UINT64", "FORMAT_INT64", "FORMAT_UINT64", "PARSE_REAL", "FORMAT_REAL", "PARSE_BOOLEAN", "BOOLEAN_TEXT", "STRING_LENGTH", "STRING_COPY", "STRING_CONCAT", "STRING_EQUALS", "STRING_UTF8_VALID", "REGEX_MATCH", "REGEX_SEARCH", "RANDOM_SEED", "RANDOM_UINT32", "RANDOM_RANGE", "RANDOM_REAL", "HANDLE_CREATE", "HANDLE_COUNT", "HANDLE_CLEAR", "HANDLE_DESTROY", "HANDLE_SET_II", "HANDLE_GET_II", "HANDLE_DELETE_INTEGER", "HANDLE_HAS_INTEGER", "HANDLE_INTEGER_INTEGER"];


    private static readonly SyntaxHighlightingRule[] Rules = [
        new(@"(?i)\b(ARG_COUNT|ARG|DATETIME_NOW|DATETIME_FORMAT_VALUE|JSON_[A-Z_]+|CRYPTO_[A-Z0-9_]+|PARSE_[A-Z0-9_]+|FORMAT_[A-Z0-9_]+|BOOLEAN_TEXT|STRING_[A-Z_]+|REGEX_[A-Z_]+|RANDOM_[A-Z0-9_]+)\b", SyntaxTokenCategory.Function),
        new(@"(?i)\b(MODULE|IMPORT|CONST|TYPE|RECORD|ARRAY|OF|VAR|PROCEDURE|BEGIN|END|IF|THEN|ELSIF|ELSE|CASE|WHILE|DO|REPEAT|UNTIL|FOR|TO|BY|LOOP|EXIT)\b", SyntaxTokenCategory.Keyword),
        new(@"(?i)\b(INTEGER|CARDINAL|INTEGER64|CARDINAL64|REAL|BOOLEAN|CHAR)\b", SyntaxTokenCategory.Type),
        new(@"\b(InOut|RealInOut|MathLib0)\.[A-Za-z_][A-Za-z0-9_]*", SyntaxTokenCategory.Function),
        new("\"(?:\\\\.|[^\"\\\\])*\"", SyntaxTokenCategory.String),
        new(@"\b\d+(?:\.\d+)?(?:[Ee][+-]?\d+)?\b", SyntaxTokenCategory.Number),
        new(@"(?s)\(\*.*?\*\)|//[^\r\n]*", SyntaxTokenCategory.Comment)
    ];

    public string Id => "modula-2-bounded";
    public string Name => "Modula-2 (bounded subset)";
    public IReadOnlyList<string> SourceExtensions => [".mod"];
    public IReadOnlyList<string> CompletionWords => Words;
    public IReadOnlyList<SyntaxHighlightingRule> HighlightingRules => Rules;

    public string GenerateC(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new ModulaParser(source).Generate();
    }

    public string GetManualMarkdown()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Modula2Core.Manual.md")
            ?? throw new InvalidOperationException("The Modula-2 manual resource is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}

internal enum M2TokenKind { Identifier, Number, String, Symbol, End }
internal sealed record M2Token(M2TokenKind Kind, string Text, int Line, int Column);
internal sealed record M2Variable(string Name, string CType, bool IsArray, string? ElementType);
internal sealed record M2Procedure(string Name, string Body);

internal sealed class ModulaParser
{
    private readonly List<M2Token> _tokens;
    private readonly Dictionary<string, M2Variable> _variables = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _types = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _constants = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, M2Procedure> _procedures = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _enumValues = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _arrayTypes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _arrayElementTypes = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _imports = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _typeC = [];
    private readonly List<string> _constantC = [];
    private readonly List<string> _variableC = [];
    private readonly List<string> _runtimeGlobals = [];
    private readonly HashSet<string> _runtimePrototypes = new(StringComparer.Ordinal);
    private readonly List<M2Token> _pendingCalls = [];
    private readonly StringBuilder _mainBody = new();
    private string? _moduleName;
    private int _temporary;
    private int _loopDepth;
    private bool _needsIo;
    private bool _needsIoWriteText;
    private bool _needsIoWriteInteger;
    private bool _needsIoWriteReal;
    private bool _needsIoNewline;
    private bool _needsIoReadLine;
    private bool _needsIoReadNumber;
    private bool _needsMath;
    private bool _needsArgs;
    private bool _needsDateTime;
    private bool _needsStdint;
    private string? _currentProcedure;

    public ModulaParser(string source) => _tokens = Lex(source);

    public string Generate()
    {
        Expect("MODULE"); M2Token module = ExpectIdentifier(); _moduleName = module.Text; Expect(";");
        if (Match("IMPORT"))
        {
            do { M2Token imported = ExpectIdentifier(); if (imported.Text is not ("InOut" or "RealInOut" or "MathLib0")) Error(imported, $"Unsupported module '{imported.Text}'. This core maps InOut, RealInOut, and MathLib0 only."); _imports.Add(imported.Text); } while (Match(","));
            Expect(";");
        }
        while (Is("CONST")) ParseConstants();
        while (Is("TYPE")) ParseTypes();
        while (Is("VAR")) ParseVariables();
        while (Is("PROCEDURE")) ParseProcedure();
        Expect("BEGIN"); EmitBlock(_mainBody, ["END"]); Expect("END");
        M2Token endName = ExpectIdentifier(); if (!endName.Text.Equals(_moduleName, StringComparison.OrdinalIgnoreCase)) Error(endName, "Module END name does not match MODULE declaration.");
        if (!Match(".") && !Match(";")) Error(Current, "Expected '.' after the module END name."); ExpectEnd();
        foreach (M2Token call in _pendingCalls) if (!_procedures.ContainsKey(Normalize(call.Text))) Error(call, $"Procedure '{call.Text}' is not declared.");

        var c = new StringBuilder();
        if (_needsStdint || _runtimePrototypes.Any(value => value.StartsWith("uint32_t ", StringComparison.Ordinal))) c.AppendLine("#include <stdint.h>");
        if (_needsIo || _runtimePrototypes.Count != 0 || _runtimeGlobals.Any(value => value.StartsWith("size_t ", StringComparison.Ordinal))) c.AppendLine("#include <stddef.h>");
        if (_needsIoWriteText) c.AppendLine("static void rb_console_write_text(const char *text);");
        if (_needsIoWriteInteger) c.AppendLine("static void rb_console_write_integer(int value, int width);");
        if (_needsIoWriteReal) c.AppendLine("static void rb_console_write_real(double value, int precision);");
        if (_needsIoNewline) c.AppendLine("static void rb_console_newline(void);");
        if (_needsIoReadLine) c.AppendLine("static int rb_console_read_line(char *buffer, size_t capacity);");
        if (_needsIoReadNumber) c.AppendLine("static int rb_console_read_number(double *value);");
        if (_needsArgs) c.AppendLine("static int rb_args_count(void);\nstatic const char *rb_args_get(int index);");
        if (_needsDateTime) c.AppendLine("static double rb_datetime_now(void);");
        foreach (string prototype in _runtimePrototypes.OrderBy(value => value, StringComparer.Ordinal)) c.AppendLine("static " + prototype);
        if (_needsIo || _needsStdint || _needsMath || _needsArgs || _needsDateTime || _runtimePrototypes.Count != 0) c.AppendLine();
        foreach (string declaration in _typeC) c.AppendLine(declaration);
        if (_typeC.Count != 0) c.AppendLine();
        foreach (string declaration in _constantC) c.AppendLine(declaration);
        if (_constantC.Count != 0) c.AppendLine();
        foreach (string declaration in _variableC) c.AppendLine(declaration);
        if (_variableC.Count != 0) c.AppendLine();
        foreach (string global in _runtimeGlobals) c.AppendLine(global);
        if (_runtimeGlobals.Count != 0) c.AppendLine();
        foreach (M2Procedure procedure in _procedures.Values) c.Append("static void ").Append(procedure.Name).AppendLine("(void);");
        if (_procedures.Count != 0) c.AppendLine();
        foreach (M2Procedure procedure in _procedures.Values) c.Append("static void ").Append(procedure.Name).AppendLine("(void)").AppendLine("{")
            .Append(procedure.Body).AppendLine("}").AppendLine();
        c.AppendLine("int main(void)").AppendLine("{").Append(_mainBody).AppendLine("    return 0;").AppendLine("}");
        return c.ToString().Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", Environment.NewLine, StringComparison.Ordinal);
    }

    private void ParseConstants()
    {
        Expect("CONST");
        while (IsIdentifier() && !Is("TYPE") && !Is("VAR") && !Is("PROCEDURE") && !Is("BEGIN"))
        {
            M2Token name = ExpectIdentifier(); Expect("=");
            M2Token value = Take();
            string cValue = value.Kind switch
            {
                M2TokenKind.Number => value.Text,
                M2TokenKind.String => value.Text,
                M2TokenKind.Identifier when IsWord(value, "TRUE") => "1",
                M2TokenKind.Identifier when IsWord(value, "FALSE") => "0",
                _ => throw Syntax(value, "Constants in this subset must be numeric, string, or boolean literals.")
            };
            Expect(";"); string cname = Normalize(name.Text);
            if (_constants.ContainsKey(cname) || _types.ContainsKey(cname) || _variables.ContainsKey(cname)) Error(name, $"'{name.Text}' is already declared.");
            _constants.Add(cname, cValue); _constantC.Add("#define " + cname + " (" + cValue + ")");
        }
    }

    private void ParseTypes()
    {
        Expect("TYPE");
        while (IsIdentifier() && !Is("VAR") && !Is("PROCEDURE") && !Is("BEGIN"))
        {
            M2Token name = ExpectIdentifier(); string cname = Normalize(name.Text); Expect("=");
            if (_types.ContainsKey(cname) || _constants.ContainsKey(cname)) Error(name, $"'{name.Text}' is already declared.");
            if (Match("RECORD"))
            {
                string record = "typedef struct " + cname + " {"; bool any = false;
                while (!Is("END"))
                {
                    var fields = new List<string>(); do { fields.Add(Normalize(ExpectIdentifier().Text)); } while (Match(","));
                    Expect(":"); string fieldType = ParseTypeReference(name);
                    foreach (string field in fields) record += " " + fieldType + " " + field + ";";
                    Expect(";"); any = true;
                }
                Expect("END"); Expect(";"); if (!any) Error(name, "Empty RECORD types are not supported.");
                record += " } " + cname + ";"; _typeC.Add(record); _types.Add(cname, cname);
            }
            else if (Match("ARRAY"))
            {
                Expect("["); int lower = ParseIntegerConstant("array lower bound"); Expect(".."); int upper = ParseIntegerConstant("array upper bound"); Expect("]"); Expect("OF"); string element = ParseTypeReference(name); Expect(";");
                if (lower != 0) Error(name, "Non-zero array lower bounds are outside this subset; declare arrays from zero.");
                long count = (long)upper - lower + 1; if (count < 1 || count > 1_000_000) Error(name, "Array bounds must define between 1 and 1000000 elements.");
                _typeC.Add("typedef " + element + " " + cname + "[" + count.ToString(CultureInfo.InvariantCulture) + "];"); _types.Add(cname, cname); _arrayTypes.Add(cname); _arrayElementTypes.Add(cname, element);
            }
            else if (Match("("))
            {
                var values = new List<string>();
                do
                {
                    M2Token member = ExpectIdentifier(); string enumName = cname + "_" + Normalize(member.Text)[3..];
                    if (!_enumValues.TryAdd(Normalize(member.Text), enumName)) Error(member, $"Duplicate enumeration member '{member.Text}'.");
                    values.Add(enumName);
                } while (Match(","));
                Expect(")"); Expect(";");
                _typeC.Add("typedef enum { " + string.Join(", ", values) + " } " + cname + ";"); _types.Add(cname, cname);
            }
            else if (Current.Kind == M2TokenKind.Number)
            {
                int lower = ParseIntegerConstant("subrange lower bound"); Expect(".."); int upper = ParseIntegerConstant("subrange upper bound"); Expect(";");
                if (upper < lower) Error(name, "A subrange upper bound must not be less than its lower bound.");
                _typeC.Add("typedef int32_t " + cname + ";"); _types.Add(cname, "int32_t"); _needsStdint = true;
            }
            else
            {
                string alias = ParseTypeReference(name); Expect(";"); _typeC.Add("typedef " + alias + " " + cname + ";"); _types.Add(cname, cname);
            }
        }
    }

    private void ParseVariables()
    {
        Expect("VAR");
        while (IsIdentifier() && !Is("PROCEDURE") && !Is("BEGIN"))
        {
            var names = new List<M2Token>(); do { names.Add(ExpectIdentifier()); } while (Match(","));
            Expect(":"); M2Token typeName = ExpectIdentifier(); string cname = Normalize(typeName.Text);
            if (!_types.TryGetValue(cname, out string? cType))
            {
                cType = typeName.Text.ToUpperInvariant() switch
                {
                    "INTEGER" => "int32_t", "CARDINAL" => "uint32_t", "INTEGER64" => "int64_t", "CARDINAL64" => "uint64_t",
                    "REAL" => "double", "BOOLEAN" => "int", "CHAR" => "char",
                    _ => throw Syntax(typeName, $"Unknown type '{typeName.Text}'. Declare it in TYPE first.")
                };
                if (cType is "int32_t" or "uint32_t" or "int64_t" or "uint64_t") _needsStdint = true;
            }
            Expect(";");
            foreach (M2Token name in names)
            {
                string varName = Normalize(name.Text);
                if (_variables.ContainsKey(varName) || _constants.ContainsKey(varName) || _types.ContainsKey(varName)) Error(name, $"'{name.Text}' is already declared.");
                _variables.Add(varName, new M2Variable(varName, cType, _arrayTypes.Contains(cname), _arrayElementTypes.GetValueOrDefault(cname)));
                _variableC.Add(cType + " " + varName + ";");
            }
        }
    }

    private void ParseProcedure()
    {
        Expect("PROCEDURE"); M2Token token = ExpectIdentifier(); string name = Normalize(token.Text);
        if (_procedures.ContainsKey(name) || _variables.ContainsKey(name)) Error(token, $"'{token.Text}' is already declared.");
        if (Is("(") ) Error(Current, "Procedure parameters are not in this bounded subset; use zero-argument procedures.");
        Expect(";"); _currentProcedure = name;
        var body = new StringBuilder();
        if (Match("BEGIN")) EmitBlock(body, ["END"]);
        else EmitBlock(body, ["END"]);
        Expect("END"); if (IsIdentifier()) { M2Token end = ExpectIdentifier(); if (!end.Text.Equals(token.Text, StringComparison.OrdinalIgnoreCase)) Error(end, "Procedure END name does not match its declaration."); }
        Expect(";"); _currentProcedure = null; _procedures.Add(name, new M2Procedure(name, body.ToString()));
    }

    private void EmitBlock(StringBuilder output, string[] stops)
    {
        while (Current.Kind != M2TokenKind.End && !stops.Any(Is)) EmitStatement(output);
    }

    private void EmitStatement(StringBuilder output)
    {
        if (Match("IF"))
        {
            string condition = ParseExpression(); Expect("THEN"); output.Append("    if (").Append(ConditionExpression(condition)).AppendLine(") {");
            var body = new StringBuilder(); EmitBlock(body, ["ELSIF", "ELSE", "END"]); output.Append(Indent(body, 1));
            while (Match("ELSIF"))
            {
                string elsif = ParseExpression(); Expect("THEN"); output.Append("    } else if (").Append(ConditionExpression(elsif)).AppendLine(") {");
                body = new StringBuilder(); EmitBlock(body, ["ELSIF", "ELSE", "END"]); output.Append(Indent(body, 1));
            }
            if (Match("ELSE")) { output.AppendLine("    } else {"); body = new StringBuilder(); EmitBlock(body, ["END"]); output.Append(Indent(body, 1)); }
            Expect("END"); Match(";"); output.AppendLine("    }"); return;
        }
        if (Match("CASE")) { EmitCase(output); return; }
        if (Match("WHILE"))
        {
            string condition = ParseExpression(); Expect("DO"); output.Append("    while (").Append(ConditionExpression(condition)).AppendLine(") {"); _loopDepth++; var body = new StringBuilder(); EmitBlock(body, ["END"]); _loopDepth--; output.Append(Indent(body, 1)); Expect("END"); Match(";"); output.AppendLine("    }"); return;
        }
        if (Match("REPEAT"))
        {
            output.AppendLine("    do {"); _loopDepth++; var body = new StringBuilder(); EmitBlock(body, ["UNTIL"]); _loopDepth--; output.Append(Indent(body, 1)); Expect("UNTIL"); string condition = ParseExpression(); Match(";"); output.Append("    } while (!(").Append(condition).AppendLine("));"); return;
        }
        if (Match("FOR"))
        {
            M2Token target = ExpectIdentifier(); M2Variable variable = GetVariable(target); if (variable.IsArray || variable.CType != "int32_t") Error(target, "FOR requires a scalar INTEGER control variable.");
            Expect(":="); string first = ParseExpression(); Expect("TO"); string last = ParseExpression(); string step = Match("BY") ? ParseExpression() : "1"; Expect("DO");
            int id = ++_temporary; string limit = "_m2_limit" + id, stride = "_m2_step" + id; _needsStdint = true;
            output.Append("    { int64_t ").Append(limit).Append(" = (int64_t)(").Append(last).Append("); int64_t ").Append(stride).Append(" = (int64_t)(").Append(step).AppendLine(");")
                .Append("        for (").Append(variable.Name).Append(" = (int32_t)(").Append(first).Append("); ").Append(stride).Append(" != 0 && (").Append(stride).Append(" > 0 ? (int64_t)").Append(variable.Name).Append(" <= ").Append(limit).Append(" : (int64_t)").Append(variable.Name).Append(" >= ").Append(limit).Append("); ").Append(variable.Name).Append(" += (int32_t)").Append(stride).AppendLine(") {");
            _loopDepth++; var body = new StringBuilder(); EmitBlock(body, ["END"]); _loopDepth--; output.Append(Indent(body, 2)); Expect("END"); Match(";"); output.AppendLine("        }").AppendLine("    }"); return;
        }
        if (Match("LOOP"))
        {
            output.AppendLine("    for (;;) {"); _loopDepth++; var body = new StringBuilder(); EmitBlock(body, ["END"]); _loopDepth--; output.Append(Indent(body, 1)); Expect("END"); Match(";"); output.AppendLine("    }"); return;
        }
        if (Match("EXIT"))
        {
            if (_loopDepth == 0) Error(Previous, "EXIT is valid only inside a loop.");
            if (Match("WHEN")) { string condition = ParseExpression(); Match(";"); output.Append("    if (").Append(ConditionExpression(condition)).AppendLine(") break;"); }
            else { Match(";"); output.AppendLine("    break;"); }
            return;
        }
        if (IsIdentifier())
        {
            M2Token target = ExpectIdentifier();
            if (Match("."))
            {
                M2Token member = ExpectIdentifier();
                if (Match("("))
                {
                    if (target.Text.Equals("MathLib0", StringComparison.OrdinalIgnoreCase))
                    {
                        string function = GetMathFunction(target, member); string argument = ParseExpression();
                        if (Match(",")) Error(Current, "MathLib0 functions in this subset take one argument.");
                        Expect(")"); Match(";"); output.Append("    (void)").Append(function).Append('(').Append(argument).AppendLine(");"); return;
                    }
                    EmitLibraryCall(output, target, member); return;
                }
                if (target.Text is "InOut" or "RealInOut" && member.Text.Equals("WriteLn", StringComparison.OrdinalIgnoreCase))
                {
                    RequireImport(target); Match(";"); _needsIo = true; _needsIoNewline = true; output.AppendLine("    rb_console_newline();"); return;
                }
                string designator = ResolveVariable(target) + "." + Normalize(member.Text);
                ParseDesignatorTail(ref designator, target);
                Expect(":="); string value = ParseExpression(); Expect(";"); output.Append("    ").Append(designator).Append(" = ").Append(value).AppendLine(";"); return;
            }
            string name = Normalize(target.Text);
            if (Match("("))
            {
                if (!Match(")")) Error(Current, "Procedure calls in this subset take no arguments."); Match(";"); _pendingCalls.Add(target); output.Append("    ").Append(name).AppendLine("();"); return;
            }
            if (Current.Text == ";" && !_variables.ContainsKey(name))
            {
                Match(";"); _pendingCalls.Add(target); output.Append("    ").Append(name).AppendLine("();"); return;
            }
            string lhs = ResolveVariable(target); ParseDesignatorTail(ref lhs, target);
            Expect(":="); string expression = ParseExpression(); Match(";"); output.Append("    ").Append(lhs).Append(" = ").Append(expression).AppendLine(";"); return;
        }
        Error(Current, $"Unsupported statement beginning with '{Current.Text}'.");
    }

    private void EmitCase(StringBuilder output)
    {
        string selector = ParseExpression(); Expect("OF"); output.Append("    switch (").Append(selector).AppendLine(") {");
        bool haveArm = false;
        do
        {
            if (Match("ELSE"))
            {
                output.AppendLine("    default:"); var fallback = new StringBuilder(); EmitBlock(fallback, ["END"]); output.Append(Indent(fallback, 2)).AppendLine("        break;");
                Expect("END"); Match(";"); output.AppendLine("    }"); return;
            }
            if (Match("|")) { if (!haveArm) Error(Previous, "CASE separator has no preceding arm."); }
            var labels = new List<string>();
            do { labels.Add(ParseCaseLabel()); } while (Match(","));
            Expect(":"); foreach (string label in labels) output.Append("    case ").Append(label).AppendLine(":");
            var body = new StringBuilder(); EmitBlock(body, ["|", "ELSE", "END"]); output.Append(Indent(body, 2)).AppendLine("        break;"); haveArm = true;
        } while (Is("|") || Is("ELSE"));
        Expect("END"); Match(";"); output.AppendLine("    }");
    }

    private string ParseCaseLabel()
    {
        M2Token token = Take();
        if (token.Kind == M2TokenKind.Number)
        {
            if (long.TryParse(token.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)) return token.Text;
            Error(token, "CASE labels must be integer constants.");
        }
        if (token.Kind == M2TokenKind.Identifier)
        {
            string name = Normalize(token.Text);
            if (_constants.TryGetValue(name, out string? constant) && long.TryParse(constant, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)) return name;
            if (_enumValues.TryGetValue(name, out string? enumName)) return enumName;
        }
        Error(token, "CASE labels must be integer, named constant, or enumeration literals."); return string.Empty;
    }

    private void EmitLibraryCall(StringBuilder output, M2Token module, M2Token member)
    {
        string moduleName = module.Text; string operation = member.Text;
        if (moduleName is "InOut" or "RealInOut")
        {
            RequireImport(module);
            if (operation.Equals("WriteLn", StringComparison.OrdinalIgnoreCase))
            {
                if (!Match(")")) Error(Current, "WriteLn takes no arguments in this subset."); Match(";"); _needsIo = true; _needsIoNewline = true; output.AppendLine("    rb_console_newline();"); return;
            }
            if (operation.Equals("WriteString", StringComparison.OrdinalIgnoreCase))
            {
                string text = string.Empty;
                if (Current.Kind == M2TokenKind.String) text = Take().Text;
                else if (Is("ARG") && Peek(1).Text == "(")
                {
                    Take(); Expect("("); string index = ParseExpression(); Expect(")"); _needsArgs = true; text = "rb_args_get((int)(" + index + "))";
                }
                else if ((Is("BOOLEAN_TEXT") || Is("DATETIME_FORMAT_VALUE")) && Peek(1).Text == "(")
                    text = ParseRuntimeIntrinsic(Take());
                else if (IsIdentifier() && GetVariable(Current) is { IsArray: true, ElementType: "char" } buffer)
                {
                    Take(); text = "(const char*)" + buffer.Name;
                }
                else Error(Current, "WriteString accepts a string literal, ARRAY OF CHAR, ARG(index), BOOLEAN_TEXT(value), or DATETIME_FORMAT_VALUE(...).");
                Expect(")"); Match(";"); _needsIo = true; _needsIoWriteText = true; output.Append("    rb_console_write_text(").Append(text).AppendLine(");"); return;
            }
            if (operation.Equals("WriteInt", StringComparison.OrdinalIgnoreCase))
            {
                string value = ParseExpression(); string? width = Match(",") ? ParseExpression() : null; Expect(")"); Match(";"); _needsIo = true; _needsIoWriteInteger = true;
                output.Append("    rb_console_write_integer((int)(").Append(value).Append("), ").Append(width is null ? "0" : "(int)(" + width + ")").AppendLine(");"); return;
            }
            if (operation.Equals("WriteReal", StringComparison.OrdinalIgnoreCase) && moduleName == "RealInOut")
            {
                string value = ParseExpression(); string? precision = Match(",") ? ParseExpression() : null; Expect(")"); Match(";"); _needsIo = true; _needsIoWriteReal = true;
                output.Append("    rb_console_write_real((double)(").Append(value).Append("), ").Append(precision is null ? "17" : "(int)(" + precision + ")").AppendLine(");"); return;
            }
            if (operation.Equals("ReadInt", StringComparison.OrdinalIgnoreCase) && moduleName == "InOut" || operation.Equals("ReadReal", StringComparison.OrdinalIgnoreCase) && moduleName == "RealInOut")
            {
                M2Token target = ExpectIdentifier(); M2Variable variable = GetVariable(target); string targetName = variable.Name; Expect(")"); Match(";"); _needsIo = true; _needsIoReadNumber = true;
                bool integerRead = operation.Equals("ReadInt", StringComparison.OrdinalIgnoreCase);
                if (integerRead && variable.CType is not ("int32_t" or "uint32_t" or "int")) Error(target, "ReadInt requires INTEGER, CARDINAL, or BOOLEAN storage.");
                if (!integerRead && variable.CType != "double") Error(target, "ReadReal requires REAL storage.");
                int id = ++_temporary; string input = "_m2_input" + id; _needsIoReadNumber = true;
                output.Append("    { double ").Append(input).Append(" = 0.0; if (rb_console_read_number(&").Append(input).Append(") ) ").Append(targetName).Append(" = (").Append(variable.CType).Append(")").Append(input).AppendLine("; }"); return;
            }
            if (operation.Equals("ReadString", StringComparison.OrdinalIgnoreCase) && moduleName == "InOut")
            {
                M2Token target = ExpectIdentifier(); M2Variable variable = GetVariable(target);
                if (!variable.IsArray || variable.ElementType != "char") Error(target, "ReadString requires an ARRAY OF CHAR target.");
                Expect(")"); Match(";"); _needsIo = true; _needsIoReadLine = true;
                output.Append("    if (!rb_console_read_line((char*)").Append(variable.Name).Append(", sizeof ").Append(variable.Name).Append(")) ").Append(variable.Name).AppendLine("[0] = 0;"); return;
            }
            Error(member, $"Unsupported {moduleName} mapping '{operation}'. Supported mappings are WriteString, WriteInt, WriteLn, ReadInt, and RealInOut.WriteReal/ReadReal.");
        }
        if (moduleName == "MathLib0")
        {
            RequireImport(module);
            string mapped = GetMathFunction(module, member);
            string argument = ParseExpression(); if (Match(",")) Error(Current, "MathLib0 functions in this subset take one argument."); Expect(")"); Match(";"); _needsMath = true;
            output.Append("    (void)").Append(mapped).Append('(').Append(argument).AppendLine(");"); return;
        }
        Error(module, $"Unsupported module qualifier '{moduleName}'.");
    }

    private string ParseRuntimeIntrinsic(M2Token name)
    {
        string intrinsic = name.Text.ToUpperInvariant();
        Expect("(");
        if (IsHandleRuntimeIntrinsic(intrinsic))
        {
            (string helper, int arity) = intrinsic switch
            {
                "HANDLE_CREATE" => ("rb_handle_create", 1),
                "HANDLE_COUNT" => ("rb_handle_count", 1),
                "HANDLE_CLEAR" => ("rb_handle_clear", 1),
                "HANDLE_DESTROY" => ("rb_handle_destroy", 1),
                "HANDLE_SET_II" => ("rb_handle_set_ii", 3),
                "HANDLE_GET_II" => ("rb_handle_get_ii", 2),
                "HANDLE_DELETE_INTEGER" => ("rb_handle_delete_integer", 2),
                _ => ("rb_handle_has_integer", 2)
            };
            var arguments = new string[arity];
            for (int i = 0; i < arguments.Length; i++)
            {
                if (i > 0) Expect(",");
                arguments[i] = ParseExpression();
            }
            Expect(")");
            _runtimePrototypes.Add($"int {helper}({string.Join(",", Enumerable.Repeat("int", arity))});");
            return $"{helper}({string.Join(",", arguments.Select(argument => $"(int)({argument})"))})";
        }
        if (intrinsic == "DATETIME_FORMAT_VALUE")
        {
            string epoch = ParseExpression(); Expect(","); string format = ReadTextPointer(); Expect(","); string utc = ParseExpression(); Expect(")");
            _runtimePrototypes.Add("const char *rb_datetime_format_value(double,const char*,int);");
            return $"rb_datetime_format_value((double)({epoch}),{format},(int)({utc}))";
        }
        if (intrinsic is "RANDOM_SEED" or "RANDOM_UINT32" or "RANDOM_RANGE" or "RANDOM_REAL")
        {
            string first = intrinsic == "RANDOM_UINT32" || intrinsic == "RANDOM_REAL" ? string.Empty : ParseExpression();
            string second = string.Empty;
            if (intrinsic == "RANDOM_RANGE") { Expect(","); second = ParseExpression(); }
            Expect(")"); _needsStdint = true;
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
            string text = ReadTextPointer(); Expect(","); M2Token target = ExpectIdentifier(); M2Variable variable = GetVariable(target);
            string type = intrinsic switch { "PARSE_INT64" => "int64_t", "PARSE_UINT64" => "uint64_t", "PARSE_REAL" => "double", _ => "int" };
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
            string buffer = ReadCharBuffer(); Expect(","); string capacity = ParseExpression(); Expect(")");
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
            string output = ReadCharBuffer(); Expect(","); string capacity = ParseExpression(); Expect(",");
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
            string path = ReadTextPointer(); Expect(","); string output = ReadCharBuffer(); Expect(","); string capacity = ParseExpression(); Expect(")");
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
            string json = ReadTextPointer(); Expect(","); string key = ReadTextPointer(); Expect(","); string output = ReadCharBuffer(); Expect(","); string capacity = ParseExpression(); Expect(")");
            _runtimePrototypes.Add("int rb_json_get_string(const char*,const char*,char*,size_t);"); return $"rb_json_get_string({json},{key},{output},(size_t)({capacity}))";
        }
        if (intrinsic == "JSON_GET_NUMBER" || intrinsic == "JSON_GET_BOOLEAN")
        {
            string json = ReadTextPointer(); Expect(","); string key = ReadTextPointer(); Expect(","); M2Token target = ExpectIdentifier(); M2Variable variable = GetVariable(target);
            string helper = intrinsic == "JSON_GET_NUMBER" ? "rb_json_get_number" : "rb_json_get_boolean";
            string type = intrinsic == "JSON_GET_NUMBER" ? "double" : "int";
            if (variable.IsArray || intrinsic == "JSON_GET_NUMBER" && variable.CType != "double" || intrinsic == "JSON_GET_BOOLEAN" && variable.CType is not ("int32_t" or "uint32_t" or "int"))
                Error(target, intrinsic == "JSON_GET_NUMBER" ? "JSON_GET_NUMBER target must be a scalar REAL." : "JSON_GET_BOOLEAN target must be a scalar INTEGER, CARDINAL, or BOOLEAN.");
            Expect(")"); int id = ++_temporary; string temporary = "m2_json_value_" + id; string status = "m2_json_status_" + id;
            _runtimeGlobals.Add(type + " " + temporary + ";"); _runtimeGlobals.Add("int " + status + ";");
            _runtimePrototypes.Add(intrinsic == "JSON_GET_NUMBER" ? "int rb_json_get_number(const char*,const char*,double*);" : "int rb_json_get_boolean(const char*,const char*,int*);");
            return $"(({status} = 0), ({temporary} = 0), ({status} = {helper}({json},{key},&{temporary})), ({variable.Name} = ({variable.CType}){temporary}), {status})";
        }
        if (intrinsic == "JSON_ENCODE_STRING")
        {
            string input = ReadTextPointer(); Expect(","); string output = ReadCharBuffer(); Expect(","); string capacity = ParseExpression(); Expect(")");
            _runtimePrototypes.Add("int rb_json_encode_string(const char*,char*,size_t);"); return $"rb_json_encode_string({input},{output},(size_t)({capacity}))";
        }
        if (intrinsic is "CRYPTO_SHA1" or "CRYPTO_SHA224" or "CRYPTO_SHA256")
        {
            string input = ReadBytePointer(); Expect(","); string length = ParseExpression(); Expect(","); string output = ReadCharBuffer(); Expect(","); string capacity = ParseExpression(); Expect(")");
            string helper = intrinsic switch { "CRYPTO_SHA1" => "rb_crypto_sha1", "CRYPTO_SHA224" => "rb_crypto_sha224", _ => "rb_crypto_sha256" };
            _runtimePrototypes.Add($"int {helper}(const unsigned char*,size_t,char*,size_t);"); return $"{helper}({input},(size_t)({length}),{output},(size_t)({capacity}))";
        }
        if (intrinsic is "CRYPTO_BASE64_ENCODE" or "CRYPTO_HEX_ENCODE")
        {
            string input = ReadBytePointer(); Expect(","); string length = ParseExpression(); Expect(","); string output = ReadCharBuffer(); Expect(","); string capacity = ParseExpression(); Expect(")");
            string helper = intrinsic == "CRYPTO_BASE64_ENCODE" ? "rb_crypto_base64_encode" : "rb_crypto_hex_encode";
            _runtimePrototypes.Add($"int {helper}(const unsigned char*,size_t,char*,size_t);"); return $"{helper}({input},(size_t)({length}),{output},(size_t)({capacity}))";
        }
        if (intrinsic is "CRYPTO_BASE64_DECODE" or "CRYPTO_HEX_DECODE")
        {
            string input = ReadTextPointer(); Expect(","); string output = ReadCharBuffer(); Expect(","); string capacity = ParseExpression(); Expect(","); M2Token target = ExpectIdentifier(); M2Variable variable = GetVariable(target);
            if (variable.IsArray || variable.CType is not ("int32_t" or "uint32_t" or "int")) Error(target, "Decode output-length target must be a scalar INTEGER, CARDINAL, or BOOLEAN.");
            Expect(")"); int id = ++_temporary; string size = "m2_crypto_size_" + id; string status = "m2_crypto_status_" + id;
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
        if (Current.Kind == M2TokenKind.String) return Take().Text;
        if (Is("BOOLEAN_TEXT") && Peek(1).Text == "(") return ParseRuntimeIntrinsic(Take());
        M2Token token = ExpectIdentifier(); M2Variable variable = GetVariable(token);
        if (!variable.IsArray || variable.ElementType != "char") Error(token, "Text arguments must be string literals or ARRAY OF CHAR variables.");
        return "(const char*)" + variable.Name;
    }

    private string ReadBytePointer()
    {
        if (Current.Kind == M2TokenKind.String) return "(const unsigned char*)" + Take().Text;
        M2Token token = ExpectIdentifier(); M2Variable variable = GetVariable(token);
        if (!variable.IsArray || variable.ElementType != "char") Error(token, "Byte input arguments must be string literals or ARRAY OF CHAR variables.");
        return "(const unsigned char*)" + variable.Name;
    }

    private string ReadCharBuffer()
    {
        M2Token token = ExpectIdentifier(); M2Variable variable = GetVariable(token);
        if (!variable.IsArray || variable.ElementType != "char") Error(token, "Output buffers must be declared ARRAY OF CHAR.");
        return "(char*)" + variable.Name;
    }

    private static bool IsRuntimeIntrinsic(string name) => name.Equals("DATETIME_FORMAT_VALUE", StringComparison.OrdinalIgnoreCase)
        || IsHandleRuntimeIntrinsic(name)
        || name.StartsWith("JSON_", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("CRYPTO_", StringComparison.OrdinalIgnoreCase)
        || name.ToUpperInvariant() is "PARSE_INT64" or "PARSE_UINT64" or "FORMAT_INT64" or "FORMAT_UINT64"
            or "PARSE_REAL" or "FORMAT_REAL" or "PARSE_BOOLEAN" or "BOOLEAN_TEXT"
            or "STRING_LENGTH" or "STRING_COPY" or "STRING_CONCAT" or "STRING_EQUALS" or "STRING_UTF8_VALID" or "REGEX_MATCH" or "REGEX_SEARCH"
            or "RANDOM_SEED" or "RANDOM_UINT32" or "RANDOM_RANGE" or "RANDOM_REAL";

    private static bool IsHandleRuntimeIntrinsic(string name) => name.ToUpperInvariant() is "HANDLE_CREATE" or "HANDLE_COUNT" or "HANDLE_CLEAR" or "HANDLE_DESTROY"
        or "HANDLE_SET_II" or "HANDLE_GET_II" or "HANDLE_DELETE_INTEGER" or "HANDLE_HAS_INTEGER";

    private string ParseExpression(int minimumPrecedence = 0)
    {
        string left = string.Empty; M2Token token = Take();
        if (token.Kind == M2TokenKind.Number) left = token.Text;
        else if (token.Kind == M2TokenKind.String) Error(token, "String literals are supported only as arguments to InOut.WriteString.");
        else if (token.Text == "(") { left = "(" + ParseExpression() + ")"; Expect(")"); }
        else if (IsWord(token, "NOT") || token.Text is "+" or "-") left = (IsWord(token, "NOT") ? "!" : token.Text) + "(" + ParseExpression(7) + ")";
        else if (token.Kind == M2TokenKind.Identifier)
        {
            if (token.Text.Equals("HANDLE_INTEGER_INTEGER", StringComparison.OrdinalIgnoreCase)) left = "4";
            else if (IsRuntimeIntrinsic(token.Text)) left = ParseRuntimeIntrinsic(token);
            else if (token.Text.Equals("ARG_COUNT", StringComparison.OrdinalIgnoreCase))
            {
                Expect("("); Expect(")"); _needsArgs = true; left = "rb_args_count()";
            }
            else if (token.Text.Equals("DATETIME_NOW", StringComparison.OrdinalIgnoreCase))
            {
                Expect("("); Expect(")"); _needsDateTime = true; left = "rb_datetime_now()";
            }
            else if (token.Text.Equals("ARG", StringComparison.OrdinalIgnoreCase)) Error(token, "ARG(index) returns text and is supported only by InOut.WriteString.");
            else if (IsLibraryIdentifier(token.Text) && Match("."))
            {
                M2Token member = ExpectIdentifier();
                if (!token.Text.Equals("MathLib0", StringComparison.OrdinalIgnoreCase)) Error(member, "InOut and RealInOut procedures are statements, not expressions.");
                Expect("("); string argument = ParseExpression();
                if (Match(",")) Error(Current, "MathLib0 functions in this subset take one argument.");
                Expect(")"); left = GetMathFunction(token, member) + "(" + argument + ")"; _needsMath = true;
            }
            else
            {
                if (IsWord(token, "TRUE")) left = "1";
                else if (IsWord(token, "FALSE")) left = "0";
                else if (_constants.ContainsKey(Normalize(token.Text))) left = Normalize(token.Text);
                else if (_enumValues.TryGetValue(Normalize(token.Text), out string? enumName)) left = enumName;
                else if (_variables.ContainsKey(Normalize(token.Text))) left = ResolveVariable(token);
                else if (_procedures.ContainsKey(Normalize(token.Text))) Error(token, "Procedures are statements and cannot be used as expressions.");
                else if (_types.ContainsKey(Normalize(token.Text))) Error(token, "Type names cannot be used as values.");
                else Error(token, $"Identifier '{token.Text}' is not declared.");
                ParseDesignatorTail(ref left, token);
                while (Match("."))
                {
                    M2Token field = ExpectIdentifier(); left += "." + Normalize(field.Text); ParseDesignatorTail(ref left, field);
                }
            }
        }
        else Error(token, $"Expected expression, found '{token.Text}'.");
        while (TryOperator(Current, out string op, out int precedence) && precedence >= minimumPrecedence)
        {
            Take(); string right = ParseExpression(precedence + 1); left = "(" + left + " " + op + " " + right + ")";
        }
        return left;
    }

    private void ParseDesignatorTail(ref string target, M2Token origin)
    {
        while (Match("[")) { string index = ParseExpression(); Expect("]"); target += "[(" + index + ")]"; }
        _ = origin;
    }

    private string ParseTypeReference(M2Token at)
    {
        M2Token token = ExpectIdentifier(); string name = Normalize(token.Text);
        if (_types.TryGetValue(name, out string? type)) return type;
        return token.Text.ToUpperInvariant() switch
        {
            "INTEGER" => SetStdint("int32_t"), "CARDINAL" => SetStdint("uint32_t"), "INTEGER64" => SetStdint("int64_t"), "CARDINAL64" => SetStdint("uint64_t"),
            "REAL" => "double", "BOOLEAN" => "int", "CHAR" => "char",
            _ => throw Syntax(token, $"Unknown type '{token.Text}' in declaration '{at.Text}'.")
        };
    }

    private string SetStdint(string type) { _needsStdint = true; return type; }
    private string GetMathFunction(M2Token module, M2Token member)
    {
        RequireImport(module);
        _needsMath = true;
        return member.Text.ToUpperInvariant() switch
        {
            "SQRT" => "rb_math_sqrt", "SIN" => "rb_math_sin", "COS" => "rb_math_cos", "TAN" => "rb_math_tan", "ARCTAN" or "ATAN" => "rb_math_atan", "EXP" => "rb_math_exp", "LN" => "rb_math_ln", "LOG" => "rb_math_log10", "ABS" => "rb_math_abs",
            _ => throw Syntax(member, $"Unsupported MathLib0 mapping '{member.Text}'. Supported functions are Sqrt, Sin, Cos, Tan, Arctan, Exp, Ln, Log, and Abs.")
        };
    }
    private string ResolveVariable(M2Token token) => _variables.TryGetValue(Normalize(token.Text), out M2Variable? variable) ? variable.Name : throw Syntax(token, $"Variable '{token.Text}' is not declared.");
    private string ResolveVariableIfKnown(M2Token token) => _variables.ContainsKey(Normalize(token.Text)) ? ResolveVariable(token) : Normalize(token.Text);
    private M2Variable GetVariable(M2Token token) => _variables.TryGetValue(Normalize(token.Text), out M2Variable? variable) ? variable : throw Syntax(token, $"Variable '{token.Text}' is not declared.");
    private void RequireImport(M2Token token) { if (!_imports.Contains(token.Text)) Error(token, $"'{token.Text}' must be listed in IMPORT before it is used."); }
    private int ParseIntegerConstant(string description)
    {
        M2Token token = Take(); int value = 0;
        if (token.Kind != M2TokenKind.Number || !int.TryParse(token.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) Error(token, $"Expected integer {description}.");
        return value;
    }
    private static bool IsLibraryIdentifier(string value) => value is "InOut" or "RealInOut" or "MathLib0";
    private static string Normalize(string value) => "m2_" + Regex.Replace(value.ToLowerInvariant(), "[^a-z0-9_]", "_");
    private static string ConditionExpression(string expression)
    {
        if (string.IsNullOrEmpty(expression) || expression[0] != '(' || expression[^1] != ')') return expression;
        int depth = 0;
        for (int index = 0; index < expression.Length; index++)
        {
            if (expression[index] == '(') depth++;
            else if (expression[index] == ')' && --depth == 0)
                return index == expression.Length - 1 ? expression[1..^1] : expression;
        }
        return expression;
    }
    private static bool TryOperator(M2Token token, out string op, out int precedence)
    {
        (op, precedence) = token.Text.ToUpperInvariant() switch
        {
            "OR" => ("||", 1), "AND" => ("&&", 2), "=" => ("==", 3), "#" => ("!=", 3), "<" => ("<", 3), "<=" => ("<=", 3), ">" => (">", 3), ">=" => (">=", 3), "+" => ("+", 4), "-" => ("-", 4), "*" => ("*", 5), "/" => ("/", 5), "DIV" => ("/", 5), "MOD" => ("%", 5), _ => (string.Empty, -1)
        };
        return precedence >= 0;
    }
    private static string Indent(StringBuilder text, int levels)
    {
        string prefix = new(' ', levels * 4); var result = new StringBuilder();
        foreach (string line in text.ToString().Split('\n')) if (line.Length != 0) result.Append(prefix).AppendLine(line.TrimEnd('\r'));
        return result.ToString();
    }

    private static List<M2Token> Lex(string source)
    {
        var tokens = new List<M2Token>(); int i = 0, line = 1, column = 1;
        while (i < source.Length)
        {
            char ch = source[i]; if (char.IsWhiteSpace(ch)) { Advance(ch); continue; }
            if (ch == '/' && i + 1 < source.Length && source[i + 1] == '/') { while (i < source.Length && source[i] is not '\r' and not '\n') Advance(source[i]); continue; }
            if (ch == '(' && i + 1 < source.Length && source[i + 1] == '*')
            {
                int startLine = line, startColumn = column, depth = 1; Advance('('); Advance('*');
                while (i < source.Length && depth > 0) { if (source[i] == '(' && i + 1 < source.Length && source[i + 1] == '*') { Advance('('); Advance('*'); depth++; } else if (source[i] == '*' && i + 1 < source.Length && source[i + 1] == ')') { Advance('*'); Advance(')'); depth--; } else Advance(source[i]); }
                if (depth != 0) throw Syntax(new M2Token(M2TokenKind.End, string.Empty, startLine, startColumn), "Unterminated (* comment."); continue;
            }
            int tokenLine = line, tokenColumn = column, start = i;
            if (char.IsLetter(ch) || ch == '_') { Advance(ch); while (i < source.Length && (char.IsLetterOrDigit(source[i]) || source[i] == '_')) Advance(source[i]); tokens.Add(new(M2TokenKind.Identifier, source[start..i], tokenLine, tokenColumn)); continue; }
            if (char.IsDigit(ch)) { Advance(ch); while (i < source.Length && char.IsDigit(source[i])) Advance(source[i]); if (i + 1 < source.Length && source[i] == '.' && source[i + 1] != '.' && char.IsDigit(source[i + 1])) { Advance('.'); while (i < source.Length && char.IsDigit(source[i])) Advance(source[i]); } if (i < source.Length && source[i] is 'e' or 'E') { Advance(source[i]); if (i < source.Length && source[i] is '+' or '-') Advance(source[i]); while (i < source.Length && char.IsDigit(source[i])) Advance(source[i]); } tokens.Add(new(M2TokenKind.Number, source[start..i], tokenLine, tokenColumn)); continue; }
            if (ch == '"')
            {
                Advance(ch); bool closed = false; while (i < source.Length) { if (source[i] == '"') { Advance('"'); if (i < source.Length && source[i] == '"') { Advance('"'); continue; } closed = true; break; } if (source[i] == '\\' && i + 1 < source.Length) { Advance(source[i]); Advance(source[i]); } else Advance(source[i]); }
                if (!closed) throw Syntax(new M2Token(M2TokenKind.String, string.Empty, tokenLine, tokenColumn), "Unterminated string literal.");
                string value = source[start..i]; tokens.Add(new(M2TokenKind.String, "\"" + value[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal).Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"", tokenLine, tokenColumn)); continue;
            }
            string pair = i + 1 < source.Length ? source.Substring(i, 2) : string.Empty;
            if (pair is ":=" or ".." or "<=" or ">=") { Advance(source[i]); Advance(source[i]); tokens.Add(new(M2TokenKind.Symbol, pair, tokenLine, tokenColumn)); continue; }
            if (";:,().[]|=<>+-*/#.".Contains(ch, StringComparison.Ordinal)) { Advance(ch); tokens.Add(new(M2TokenKind.Symbol, ch.ToString(), tokenLine, tokenColumn)); continue; }
            throw Syntax(new M2Token(M2TokenKind.Symbol, ch.ToString(), tokenLine, tokenColumn), $"Unsupported character '{ch}'.");
        }
        tokens.Add(new(M2TokenKind.End, "<end>", line, column)); return tokens;
        void Advance(char c) { i++; if (c == '\n') { line++; column = 1; } else if (c != '\r') column++; }
    }

    private M2Token Current => _tokens[Math.Min(_position, _tokens.Count - 1)];
    private int _position;
    private M2Token Previous => _tokens[Math.Max(0, _position - 1)];
    private M2Token Peek(int offset) => _tokens[Math.Min(_position + offset, _tokens.Count - 1)];
    private M2Token Take() => _tokens[_position++];
    private bool Is(string text) => Current.Text.Equals(text, StringComparison.OrdinalIgnoreCase);
    private bool IsIdentifier() => Current.Kind == M2TokenKind.Identifier;
    private bool Match(string text) { if (!Is(text)) return false; _position++; return true; }
    private M2Token ExpectIdentifier() { if (Current.Kind != M2TokenKind.Identifier) Error(Current, "Expected identifier."); return Take(); }
    private void Expect(string text) { if (!Match(text)) Error(Current, $"Expected '{text}', found '{Current.Text}'."); }
    private void ExpectEnd() { if (Current.Kind != M2TokenKind.End) Error(Current, $"Unsupported trailing syntax '{Current.Text}'."); }
    private static bool IsWord(M2Token token, string word) => token.Text.Equals(word, StringComparison.OrdinalIgnoreCase);
    private static void Error(M2Token token, string message) => throw Syntax(token, message);
    private static LanguageSyntaxException Syntax(M2Token token, string message) => new(new LanguageDiagnostic(message, token.Line, token.Column));
}
