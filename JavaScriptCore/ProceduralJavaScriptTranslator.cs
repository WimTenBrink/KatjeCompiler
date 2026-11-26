namespace JavaScriptCore;

internal enum ProceduralJsTokenKind { Identifier, Number, String, Symbol, End }
internal sealed record ProceduralJsToken(string Text, ProceduralJsTokenKind Kind, int Line, int Column);
internal enum ProceduralJsType { Number, String, Boolean, NumberArray, StringArray, BooleanArray }
internal sealed record ProceduralJsVariable(ProceduralJsType Type, bool IsConst);
internal sealed record ProceduralJsFunction(string Name, IReadOnlyList<string> Parameters, int KeywordIndex, int BodyStart, int BodyEnd);
internal sealed record ProceduralJsSwitchSection(int Start, int End, IReadOnlyList<ProceduralJsToken>? Label, bool IsDefault);

internal sealed class ProceduralJavaScriptTranslator
{
    private const int ReadLineCapacity = 1024;
    private readonly string _source;
    private readonly IReadOnlyList<ProceduralJsToken> _tokens;
    private readonly List<ProceduralJsFunction> _functions = [];
    private readonly Dictionary<int, ProceduralJsFunction> _functionsByKeyword = [];
    private readonly HashSet<string> _helpers = [];
    private readonly StringBuilder _output = new();
    private readonly List<Dictionary<string, ProceduralJsVariable>> _scopes = [];
    private int _position;
    private int _end;
    private int _indent;
    private int _loopDepth;
    private int _switchDepth;
    private bool _inFunction;
    private int _temporary;

    public ProceduralJavaScriptTranslator(string source)
    {
        _source = source;
        _tokens = Lex(source);
        _end = _tokens.Count - 1;
    }

    public string Translate()
    {
        DiscoverFunctions();
        _position = 0;
        _end = _tokens.Count - 1;
        _indent = 1;
        _inFunction = false;
        PushScope();
        while (!AtEnd)
        {
            if (Is(";")) { Advance(); continue; }
            if (_functionsByKeyword.TryGetValue(_position, out ProceduralJsFunction? topLevelFunction))
            {
                _position = topLevelFunction.BodyEnd + 1;
                continue;
            }
            ParseStatement();
        }
        string mainBody = _output.ToString();
        StringBuilder functionOutput = new();
        foreach (ProceduralJsFunction function in _functions)
        {
            _output.Clear();
            _position = function.BodyStart + 1;
            _end = function.BodyEnd;
            _indent = 1;
            _inFunction = true;
            _loopDepth = 0;
            _switchDepth = 0;
            _scopes.Clear();
            PushScope();
            foreach (string parameter in function.Parameters)
                Declare(parameter, new(ProceduralJsType.Number, false), _tokens[function.KeywordIndex]);
            bool alwaysReturns = ParseStatements();
            functionOutput.Append("static double ").Append(FunctionName(function.Name)).Append('(').Append(ParameterList(function.Parameters)).AppendLine(")");
            functionOutput.AppendLine("{");
            foreach (string parameter in function.Parameters)
                functionOutput.Append("    (void)").Append(VariableName(parameter)).AppendLine(";");
            functionOutput.Append(_output);
            if (!alwaysReturns) functionOutput.AppendLine("    return 0.0;");
            functionOutput.AppendLine("}");
            functionOutput.AppendLine();
        }

        StringBuilder result = new();
        EmitRuntimeDeclarations(result);
        foreach (ProceduralJsFunction function in _functions)
            result.Append("static double ").Append(FunctionName(function.Name)).Append('(').Append(ParameterList(function.Parameters)).AppendLine(");");
        if (_functions.Count > 0) result.AppendLine();
        result.Append(functionOutput);
        result.AppendLine("int main(void)");
        result.AppendLine("{");
        foreach (ProceduralJsFunction function in _functions)
            result.Append("    (void)").Append(FunctionName(function.Name)).AppendLine(";");
        result.Append(mainBody);
        result.AppendLine("    return 0;");
        result.AppendLine("}");
        return result.ToString();
    }

    private void EmitRuntimeDeclarations(StringBuilder result)
    {
        if (_helpers.Contains("rb_console_read_line")) result.AppendLine("#include <stddef.h>");
        if (result.Length > 0) result.AppendLine();
        if (_helpers.Contains("rb_console_write_text")) result.AppendLine("static void rb_console_write_text(const char *text);");
        if (_helpers.Contains("rb_console_write_number")) result.AppendLine("static void rb_console_write_number(double value);");
        if (_helpers.Contains("rb_console_newline")) result.AppendLine("static void rb_console_newline(void);");
        if (_helpers.Contains("rb_console_read_line")) result.AppendLine("static int rb_console_read_line(char *buffer, size_t capacity);");
        if (_helpers.Count > 0) result.AppendLine();
    }

    private void DiscoverFunctions()
    {
        int braceDepth = 0;
        for (int i = 0; i < _tokens.Count - 1; i++)
        {
            ProceduralJsToken token = _tokens[i];
            if (token.Text == "{" ) { braceDepth++; continue; }
            if (token.Text == "}") { braceDepth--; continue; }
            if (token.Text != "function" || braceDepth != 0) continue;

            ProceduralJsToken name = _tokens[i + 1];
            if (name.Kind != ProceduralJsTokenKind.Identifier) Fail("Expected a top-level function name.", name);
            if (_tokens[i + 2].Text != "(") Fail("Expected '(' after function name.", _tokens[i + 2]);
            List<string> parameters = [];
            int cursor = i + 3;
            HashSet<string> parameterNames = new(StringComparer.Ordinal);
            while (cursor < _tokens.Count && _tokens[cursor].Text != ")")
            {
                ProceduralJsToken parameter = _tokens[cursor++];
                if (parameter.Kind != ProceduralJsTokenKind.Identifier) Fail("Function parameters must be simple names.", parameter);
                if (!parameterNames.Add(parameter.Text)) Fail($"Duplicate parameter '{parameter.Text}'.", parameter);
                parameters.Add(parameter.Text);
                if (_tokens[cursor].Text == ",") cursor++;
                else if (_tokens[cursor].Text != ")") Fail("Expected ',' or ')' in parameter list.", _tokens[cursor]);
            }
            if (_tokens[cursor].Text != ")") Fail("Unterminated function parameter list.", _tokens[cursor]);
            cursor++;
            if (_tokens[cursor].Text != "{") Fail("Expected a braced function body.", _tokens[cursor]);
            int bodyStart = cursor;
            int depth = 1;
            cursor++;
            while (cursor < _tokens.Count && depth > 0)
            {
                if (_tokens[cursor].Text == "{") depth++;
                else if (_tokens[cursor].Text == "}") depth--;
                cursor++;
            }
            if (depth != 0) Fail("Unterminated function body.", _tokens[bodyStart]);
            int bodyEnd = cursor - 1;
            if (_functions.Any(existing => existing.Name == name.Text)) Fail($"Duplicate function '{name.Text}'.", name);
            ProceduralJsFunction function = new(name.Text, parameters, i, bodyStart, bodyEnd);
            _functions.Add(function);
            _functionsByKeyword.Add(i, function);
            i = bodyEnd;
        }
    }

    private bool ParseStatements()
    {
        bool alwaysReturns = false;
        while (!AtEnd)
        {
            if (_inFunction && alwaysReturns) Fail("Unreachable statement after a guaranteed return.", Current);
            alwaysReturns = ParseStatement();
        }
        return alwaysReturns;
    }

    private bool ParseStatement()
    {
        if (Is(";")) { Advance(); return false; }
        if (Is("let") || Is("const") || Is("var")) { ParseDeclaration(); return false; }
        if (Is("if")) return ParseIf();
        if (Is("while")) { ParseWhile(); return false; }
        if (Is("for")) { ParseFor(); return false; }
        if (Is("switch")) { ParseSwitch(); return false; }
        if (Is("return")) { ParseReturn(); return true; }
        if (Is("break")) { ParseBreak(); return false; }
        if (Is("continue")) { ParseContinue(); return false; }
        if (Is("{")) return ParseBlock();
        if (Is("function")) Fail("Nested functions are unsupported; closures capturing mutable outer state cannot be translated.", Current);
        if (Is("class")) Fail("Classes are not supported by this procedural JavaScript frontend.", Current);
        if (Is("new")) Fail("The 'new' operator is not supported by this procedural JavaScript frontend.", Current);
        if (Is("this")) Fail("'this' is not supported by this procedural JavaScript frontend.", Current);
        if (Is("=>")) Fail("Arrow functions and closures capturing mutable outer state are not supported.", Current);
        ParseExpressionStatement();
        return false;
    }

    private void ParseDeclaration()
    {
        ProceduralJsToken keyword = Take();
        bool isConst = keyword.Text == "const";
        ProceduralJsToken name = ExpectIdentifier("Expected a variable name.");
        IReadOnlyList<ProceduralJsToken>? initializer = null;
        if (Is("="))
        {
            Advance();
            initializer = ReadUntilStatementEnd();
        }
        else if (isConst) Fail("const declarations require an initializer.", name);
        OptionalSemicolon();

        if (initializer is { Count: > 0 } && initializer[0].Text == "[")
        {
            if (initializer[^1].Text != "]") Fail("Unterminated array initializer.", initializer[0]);
            IReadOnlyList<ProceduralJsToken> items = initializer.Skip(1).Take(initializer.Count - 2).ToArray();
            if (items.Count == 0) Fail("Arrays must be initialized with at least one element so their type is known.", name);
            IReadOnlyList<IReadOnlyList<ProceduralJsToken>> values = SplitTopLevel(items, ",");
            if (values.Any(value => value.Count == 0)) Fail("Array initializers cannot contain empty elements.", name);
            ProceduralJsType elementType = InferType(values[0]);
            if (elementType is ProceduralJsType.NumberArray or ProceduralJsType.StringArray or ProceduralJsType.BooleanArray)
                Fail("Nested arrays are not supported.", values[0][0]);
            foreach (IReadOnlyList<ProceduralJsToken> value in values)
                if (InferType(value) != elementType) Fail("Array initializers must contain values of one homogeneous type.", value[0]);
            ProceduralJsType arrayType = elementType switch
            {
                ProceduralJsType.Number => ProceduralJsType.NumberArray,
                ProceduralJsType.String => ProceduralJsType.StringArray,
                _ => ProceduralJsType.BooleanArray
            };
            Declare(name.Text, new(arrayType, isConst), name);
            string cType = elementType == ProceduralJsType.String
                ? "const char *" + (isConst ? " const" : "")
                : (isConst ? "const " : "") + CType(elementType);
            string arrayName = VariableName(name.Text);
            WriteLine(cType + " " + arrayName + "[" + values.Count.ToString(CultureInfo.InvariantCulture) + "] = { " + string.Join(", ", values.Select(RenderExpression)) + " };");
            WriteLine("(void)" + arrayName + ";");
            return;
        }

        ProceduralJsType type = initializer is null ? ProceduralJsType.Number : InferType(initializer);
        if (type is ProceduralJsType.NumberArray or ProceduralJsType.StringArray or ProceduralJsType.BooleanArray)
            Fail("Array declarations must use an initialized array literal.", name);
        Declare(name.Text, new(type, isConst), name);
        EmitVariableDeclaration(name.Text, type, isConst, initializer);
    }

    private void EmitVariableDeclaration(string name, ProceduralJsType type, bool isConst, IReadOnlyList<ProceduralJsToken>? initializer)
    {
        string cName = VariableName(name);
        if (type == ProceduralJsType.String)
        {
            bool readsLine = IsReadline(initializer);
            if (!isConst)
            {
                WriteLine("char " + cName + "_buffer[" + ReadLineCapacity.ToString(CultureInfo.InvariantCulture) + "]; ");
                if (!readsLine) WriteLine("(void)" + cName + "_buffer;");
            }
            if (readsLine)
            {
                RequireHelper("rb_console_read_line");
                if (isConst) WriteLine("char " + cName + "_buffer[" + ReadLineCapacity.ToString(CultureInfo.InvariantCulture) + "]; ");
                WriteLine("const char *" + (isConst ? " const " : " ") + cName + " = " + cName + "_buffer;");
                WriteLine("if (!rb_console_read_line(" + cName + "_buffer, sizeof " + cName + "_buffer)) " + cName + "_buffer[0] = '\\0';");
            }
            else
            {
                string value = initializer is null ? "\"\"" : RenderExpression(initializer);
                WriteLine("const char *" + (isConst ? " const " : " ") + cName + " = " + value + ";");
            }
            WriteLine("(void)" + cName + ";");
            return;
        }
        string declaration = (isConst ? "const " : "") + CType(type) + " " + cName;
        if (initializer is not null) declaration += " = " + RenderExpression(initializer);
        else declaration += type == ProceduralJsType.Boolean ? " = 0" : " = 0.0";
        WriteLine(declaration + ";");
        WriteLine("(void)" + cName + ";");
    }

    private bool ParseIf()
    {
        Advance();
        Expect("(");
        IReadOnlyList<ProceduralJsToken> condition = ReadUntilTopLevel(")");
        Expect(")");
        WriteLine("if (" + RenderExpression(condition) + ")");
        bool thenReturns = ParseControlledStatement();
        if (Is("else"))
        {
            Advance();
            WriteLine("else");
            bool elseReturns = Is("if") ? ParseIf() : ParseControlledStatement();
            return thenReturns && elseReturns;
        }
        return false;
    }

    private void ParseWhile()
    {
        Advance();
        Expect("(");
        IReadOnlyList<ProceduralJsToken> condition = ReadUntilTopLevel(")");
        Expect(")");
        WriteLine("while (" + RenderExpression(condition) + ")");
        _loopDepth++;
        ParseControlledStatement();
        _loopDepth--;
    }

    private void ParseFor()
    {
        Advance();
        Expect("(");
        PushScope();
        string initializer = string.Empty;
        if (!Is(";"))
        {
            if (Is("let") || Is("const") || Is("var")) initializer = ParseForInitializerDeclaration();
            else initializer = RenderExpression(ReadUntilTopLevel(";"));
        }
        Expect(";");
        IReadOnlyList<ProceduralJsToken> conditionTokens = Is(";") ? [] : ReadUntilTopLevel(";");
        Expect(";");
        IReadOnlyList<ProceduralJsToken> incrementTokens = Is(")") ? [] : ReadUntilTopLevel(")");
        Expect(")");
        string condition = conditionTokens.Count == 0 ? "1" : RenderExpression(conditionTokens);
        string increment = incrementTokens.Count == 0 ? string.Empty : RenderExpression(incrementTokens);
        WriteLine("for (" + initializer + "; " + condition + "; " + increment + ")");
        _loopDepth++;
        ParseControlledStatement();
        _loopDepth--;
        PopScope();
    }

    private string ParseForInitializerDeclaration()
    {
        ProceduralJsToken keyword = Take();
        ProceduralJsToken name = ExpectIdentifier("Expected a loop variable name.");
        if (Is("[")) Fail("Array declarations are not supported in a for initializer.", Current);
        IReadOnlyList<ProceduralJsToken>? value = null;
        if (Is("=")) { Advance(); value = ReadUntilTopLevel(";"); }
        else if (keyword.Text == "const") Fail("const declarations require an initializer.", name);
        ProceduralJsType type = value is null ? ProceduralJsType.Number : InferType(value);
        if (type is not (ProceduralJsType.Number or ProceduralJsType.Boolean)) Fail("for-loop variables must be numeric or boolean.", name);
        Declare(name.Text, new(type, keyword.Text == "const"), name);
        return CType(type) + " " + VariableName(name.Text) + (value is null ? " = 0" : " = " + RenderExpression(value));
    }

    private void ParseSwitch()
    {
        ProceduralJsToken switchToken = Take();
        Expect("(");
        IReadOnlyList<ProceduralJsToken> selectorTokens = ReadUntilTopLevel(")");
        Expect(")");
        Expect("{");
        List<ProceduralJsSwitchSection> sections = [];
        bool sawDefault = false;
        while (!AtEnd && !Is("}"))
        {
            bool isDefault = false;
            IReadOnlyList<ProceduralJsToken>? label = null;
            if (Is("case"))
            {
                Advance();
                label = ReadUntilTopLevel(":");
                if (label.Count == 0) Fail("Expected a case value.", Current);
                InferType(label);
                isDefault = false;
            }
            else if (Is("default"))
            {
                ProceduralJsToken token = Take();
                if (sawDefault) Fail("A switch may contain only one default clause.", token);
                sawDefault = true;
                label = null;
                isDefault = true;
            }
            else Fail("Expected case, default, or '}' in switch.", Current);
            Expect(":");
            int bodyStart = _position;
            int depth = 0;
            while (!AtEnd)
            {
                if (depth == 0 && (Is("case") || Is("default") || Is("}"))) break;
                if (Is("{")) depth++;
                else if (Is("}")) depth--;
                Advance();
            }
            sections.Add(new(bodyStart, _position, label, isDefault));
        }
        Expect("}");
        int afterSwitch = _position;
        ProceduralJsType selectorType = InferType(selectorTokens);
        if (selectorType is not (ProceduralJsType.Number or ProceduralJsType.Boolean))
            Fail("switch currently supports numeric and boolean selectors.", switchToken);
        foreach (ProceduralJsSwitchSection section in sections.Where(section => !section.IsDefault))
        {
            ProceduralJsType labelType = InferType(section.Label!);
            if (labelType is not (ProceduralJsType.Number or ProceduralJsType.Boolean))
                Fail("switch case labels must be numeric or boolean.", section.Label![0]);
        }

        string selectorName = "js_switch_value_" + (_temporary++).ToString(CultureInfo.InvariantCulture);
        string selectedName = "js_switch_case_" + (_temporary++).ToString(CultureInfo.InvariantCulture);
        int defaultIndex = sections.FindIndex(section => section.IsDefault);
        WriteLine("{");
        _indent++;
        WriteLine("double " + selectorName + " = (double)(" + RenderExpression(selectorTokens) + ");");
        WriteLine("int " + selectedName + " = -1;");
        for (int index = 0; index < sections.Count; index++)
        {
            ProceduralJsSwitchSection section = sections[index];
            if (section.IsDefault) continue;
            WriteLine("if (" + selectedName + " < 0 && " + selectorName + " == (double)(" + RenderExpression(section.Label!) + ")) " + selectedName + " = " + index.ToString(CultureInfo.InvariantCulture) + ";");
        }
        if (defaultIndex >= 0) WriteLine("if (" + selectedName + " < 0) " + selectedName + " = " + defaultIndex.ToString(CultureInfo.InvariantCulture) + ";");
        WriteLine("switch (" + selectedName + ")");
        WriteLine("{");
        _indent++;
        _switchDepth++;
        for (int index = 0; index < sections.Count; index++)
        {
            ProceduralJsSwitchSection section = sections[index];
            WriteLine("case " + index.ToString(CultureInfo.InvariantCulture) + ":");
            WriteLine("{");
            _indent++;
            PushScope();
            int previousEnd = _end;
            _end = section.End;
            _position = section.Start;
            ParseStatements();
            _end = previousEnd;
            PopScope();
            _indent--;
            WriteLine("}");
        }
        WriteLine("case -1:");
        WriteLine("break;");
        WriteLine("default:");
        WriteLine("break;");
        _switchDepth--;
        _indent--;
        WriteLine("}");
        _indent--;
        WriteLine("}");
        _position = afterSwitch;
    }

    private void ParseReturn()
    {
        ProceduralJsToken token = Take();
        if (!_inFunction) Fail("return is only valid inside a top-level function.", token);
        if (Is(";") || Is("}")) WriteLine("return 0.0;");
        else
        {
            IReadOnlyList<ProceduralJsToken> expression = ReadUntilStatementEnd();
            if (InferType(expression) is not (ProceduralJsType.Number or ProceduralJsType.Boolean))
                Fail("Top-level functions return numeric values only.", expression[0]);
            WriteLine("return (double)(" + RenderExpression(expression) + ");");
        }
        OptionalSemicolon();
    }

    private void ParseBreak()
    {
        ProceduralJsToken token = Take();
        if (_loopDepth == 0 && _switchDepth == 0) Fail("break is only valid inside a loop or switch.", token);
        WriteLine("break;");
        OptionalSemicolon();
    }

    private void ParseContinue()
    {
        ProceduralJsToken token = Take();
        if (_loopDepth == 0) Fail("continue is only valid inside a loop.", token);
        WriteLine("continue;");
        OptionalSemicolon();
    }

    private bool ParseControlledStatement()
    {
        if (!Is("{")) Fail("Control-flow bodies must use braces.", Current);
        return ParseBlock();
    }

    private bool ParseBlock()
    {
        Expect("{");
        WriteLine("{");
        _indent++;
        PushScope();
        bool alwaysReturns = false;
        while (!AtEnd && !Is("}"))
        {
            if (_inFunction && alwaysReturns) Fail("Unreachable statement after a guaranteed return.", Current);
            alwaysReturns = ParseStatement();
        }
        Expect("}");
        PopScope();
        _indent--;
        WriteLine("}");
        return alwaysReturns;
    }

    private void ParseExpressionStatement()
    {
        IReadOnlyList<ProceduralJsToken> expression = ReadUntilStatementEnd();
        OptionalSemicolon();
        if (expression.Count >= 3 && expression[0].Text == "console" && expression[1].Text == "." && expression[2].Text == "log")
        {
            if (expression.Count < 5 || expression[3].Text != "(" || expression[^1].Text != ")")
                Fail("Expected console.log(...).", expression[0]);
            IReadOnlyList<ProceduralJsToken> arguments = expression.Skip(4).Take(expression.Count - 5).ToArray();
            EmitPrintArguments(SplitTopLevel(arguments, ","), expression[0]);
            return;
        }
        if (expression.Count >= 3 && expression[0].Text == "print" && expression[1].Text == "(" && expression[^1].Text == ")")
        {
            IReadOnlyList<ProceduralJsToken> arguments = expression.Skip(2).Take(expression.Count - 3).ToArray();
            EmitPrintArguments(SplitTopLevel(arguments, ","), expression[0]);
            return;
        }
        if (TryEmitAssignment(expression)) return;
        if (expression.Any(token => token.Text == "readline"))
            Fail("readline() is supported as a string declaration or assignment initializer.", expression.First(token => token.Text == "readline"));
        _ = RenderExpression(expression);
        WriteLine(RenderExpression(expression) + ";");
    }

    private void EmitPrintArguments(IReadOnlyList<IReadOnlyList<ProceduralJsToken>> arguments, ProceduralJsToken origin)
    {
        if (arguments.Count == 1 && arguments[0].Count == 0) arguments = [];
        if (arguments.Any(argument => argument.Count == 0)) Fail("Print arguments cannot be empty.", origin);
        for (int index = 0; index < arguments.Count; index++)
        {
            if (index > 0)
            {
                RequireHelper("rb_console_write_text");
                WriteLine("rb_console_write_text(\" \");");
            }
            IReadOnlyList<ProceduralJsToken> argument = arguments[index];
            ProceduralJsType type = InferType(argument);
            string value = RenderExpression(argument);
            if (type == ProceduralJsType.String)
            {
                RequireHelper("rb_console_write_text");
                WriteLine("rb_console_write_text(" + value + ");");
            }
            else if (type == ProceduralJsType.Boolean)
            {
                RequireHelper("rb_console_write_text");
                WriteLine("if (" + value + ") rb_console_write_text(\"true\"); else rb_console_write_text(\"false\");");
            }
            else if (type is ProceduralJsType.NumberArray or ProceduralJsType.StringArray or ProceduralJsType.BooleanArray)
                Fail("Log an array element rather than an entire array.", argument[0]);
            else
            {
                RequireHelper("rb_console_write_number");
                WriteLine("rb_console_write_number((double)(" + value + ")); ");
            }
        }
        RequireHelper("rb_console_newline");
        WriteLine("rb_console_newline();");
    }

    private bool TryEmitAssignment(IReadOnlyList<ProceduralJsToken> expression)
    {
        int assignment = FindTopLevelAssignment(expression);
        if (assignment < 0) return false;
        IReadOnlyList<ProceduralJsToken> target = expression.Take(assignment).ToArray();
        IReadOnlyList<ProceduralJsToken> value = expression.Skip(assignment + 1).ToArray();
        if (value.Count == 0) Fail("Expected an assignment value.", expression[assignment]);
        if (target.Count == 1 && target[0].Kind == ProceduralJsTokenKind.Identifier)
        {
            ProceduralJsVariable variable = Lookup(target[0]);
            if (variable.IsConst) Fail($"Cannot assign to const variable '{target[0].Text}'.", target[0]);
            if (IsReadline(value))
            {
                if (variable.Type != ProceduralJsType.String) Fail("readline() can only be assigned to a string variable.", value[0]);
                string cName = VariableName(target[0].Text);
                RequireHelper("rb_console_read_line");
                WriteLine("if (!rb_console_read_line(" + cName + "_buffer, sizeof " + cName + "_buffer)) " + cName + "_buffer[0] = '\\0';");
                WriteLine(cName + " = " + cName + "_buffer;");
                return true;
            }
            ProceduralJsType valueType = InferType(value);
            if (variable.Type != valueType && !(variable.Type == ProceduralJsType.Number && valueType == ProceduralJsType.Boolean))
                Fail("Assignment value type does not match the declared variable type.", value[0]);
            string op = expression[assignment].Text;
            if (op != "=" && variable.Type is not (ProceduralJsType.Number or ProceduralJsType.Boolean))
                Fail("Compound assignment is supported only for numeric and boolean variables.", expression[assignment]);
            WriteLine(VariableName(target[0].Text) + " " + op + " " + RenderExpression(value) + ";");
            return true;
        }
        if (target.Count >= 4 && target[0].Kind == ProceduralJsTokenKind.Identifier && target[1].Text == "[")
        {
            ProceduralJsVariable variable = Lookup(target[0]);
            if (variable.IsConst) Fail($"Cannot assign to const array '{target[0].Text}'.", target[0]);
            ProceduralJsType elementType = ElementType(variable.Type, target[0]);
            int close = FindMatching(target, 1, "[", "]");
            if (close != target.Count - 1) Fail("Invalid array assignment target.", target[0]);
            ProceduralJsType valueType = InferType(value);
            if (elementType != valueType && !(elementType == ProceduralJsType.Number && valueType == ProceduralJsType.Boolean))
                Fail("Array assignment value type does not match its element type.", value[0]);
            WriteLine(VariableName(target[0].Text) + "[(int)(" + RenderExpression(target.Skip(2).Take(close - 2).ToArray()) + ")] " + expression[assignment].Text + " " + RenderExpression(value) + ";");
            return true;
        }
        return false;
    }

    private int FindTopLevelAssignment(IReadOnlyList<ProceduralJsToken> tokens)
    {
        int parentheses = 0, brackets = 0;
        for (int index = 0; index < tokens.Count; index++)
        {
            string text = tokens[index].Text;
            if (parentheses == 0 && brackets == 0 && text is "=" or "+=" or "-=" or "*=" or "/=" or "%=") return index;
            if (text == "(") parentheses++;
            else if (text == ")") parentheses--;
            else if (text == "[") brackets++;
            else if (text == "]") brackets--;
        }
        return -1;
    }

    private string RenderExpression(IReadOnlyList<ProceduralJsToken> tokens)
    {
        if (tokens.Count == 0) Fail("Expected an expression.", Current);
        for (int index = 0; index < tokens.Count; index++)
        {
            ProceduralJsToken token = tokens[index];
            if (token.Text is "class" or "new" or "this" or "super")
                Fail($"'{token.Text}' is not supported by this procedural JavaScript frontend.", token);
            if (token.Text == "prototype") Fail("Prototype access is not supported by this procedural JavaScript frontend.", token);
            if (token.Text == "=>") Fail("Arrow functions and closures capturing mutable outer state are not supported.", token);
            if (token.Text == "function") Fail("Function expressions and closures capturing mutable outer state are not supported.", token);
        }
        StringBuilder result = new();
        for (int index = 0; index < tokens.Count; index++)
        {
            ProceduralJsToken token = tokens[index];
            string text = token.Text;
            if (token.Kind == ProceduralJsTokenKind.String)
            {
                result.Append(ToCString(token));
                continue;
            }
            if (token.Kind == ProceduralJsTokenKind.Identifier)
            {
                if (text is "true" or "false") { result.Append(text == "true" ? "1" : "0"); continue; }
                if (text == "readline") Fail("readline() is supported only as a string declaration or assignment initializer.", token);
                if (index + 1 < tokens.Count && tokens[index + 1].Text == "[")
                {
                    _ = ElementType(Lookup(token).Type, token);
                    int close = FindMatching(tokens, index + 1, "[", "]");
                    if (close == index + 2) Fail("Array indexes require an expression.", tokens[index + 1]);
                    result.Append(VariableName(text)).Append("[(int)(").Append(RenderExpression(tokens.Skip(index + 2).Take(close - index - 2).ToArray())).Append(")]");
                    index = close;
                    continue;
                }
                if (index + 1 < tokens.Count && tokens[index + 1].Text == "(")
                {
                    if (text == "console" || text == "print") Fail("Console output calls are statement-only.", token);
                    if (!_functions.Any(function => function.Name == text)) Fail($"Unknown function '{text}'.", token);
                    result.Append(FunctionName(text));
                    continue;
                }
                if (text == "prototype") Fail("Prototype access is not supported by this procedural JavaScript frontend.", token);
                _ = Lookup(token);
                result.Append(VariableName(text));
                continue;
            }
            if (token.Kind == ProceduralJsTokenKind.Number)
            {
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) Fail($"Invalid numeric literal '{text}'.", token);
                result.Append(text);
                continue;
            }
            if (text is "===" or "!==") result.Append(text == "===" ? "==" : "!=");
            else if (text is "&&" or "||" or "+" or "-" or "*" or "/" or "%" or "<" or ">" or "<=" or ">=" or "==" or "!=" or "!" or "(" or ")" or "[" or "]" or "," or "=" or "+=" or "-=" or "*=" or "/=" or "%=" or "++" or "--") result.Append(text);
            else Fail($"Unsupported expression token '{text}'.", token);
        }
        return result.ToString();
    }

    private ProceduralJsType InferType(IReadOnlyList<ProceduralJsToken> tokens)
    {
        if (tokens.Count == 0) Fail("Expected an expression.", Current);
        if (tokens.Count == 1)
        {
            ProceduralJsToken token = tokens[0];
            if (token.Kind == ProceduralJsTokenKind.String) return ProceduralJsType.String;
            if (token.Kind == ProceduralJsTokenKind.Number) return ProceduralJsType.Number;
            if (token.Text is "true" or "false") return ProceduralJsType.Boolean;
            if (token.Kind == ProceduralJsTokenKind.Identifier) return Lookup(token).Type;
        }
        if (IsReadline(tokens)) return ProceduralJsType.String;
        if (tokens.Count == 4 && tokens[0].Kind == ProceduralJsTokenKind.Identifier && tokens[1].Text == "[" && tokens[3].Text == "]")
            return ElementType(Lookup(tokens[0]).Type, tokens[0]);
        if (tokens.Any(token => token.Kind == ProceduralJsTokenKind.String))
            Fail("String expressions support only a string literal, string variable, or readline() value; string coercion and concatenation are unsupported.", tokens.First(token => token.Kind == ProceduralJsTokenKind.String));
        if (tokens.Any(token => token.Text is "==" or "===" or "!=" or "!==" or "<" or ">" or "<=" or ">=" or "&&" or "||" or "!")) return ProceduralJsType.Boolean;
        return ProceduralJsType.Number;
    }

    private bool IsReadline(IReadOnlyList<ProceduralJsToken>? tokens) => tokens is { Count: 3 } && tokens[0].Text == "readline" && tokens[1].Text == "(" && tokens[2].Text == ")";

    private void Declare(string name, ProceduralJsVariable variable, ProceduralJsToken token)
    {
        Dictionary<string, ProceduralJsVariable> scope = _scopes[^1];
        if (!scope.TryAdd(name, variable)) Fail($"Duplicate declaration of '{name}' in the same scope.", token);
    }

    private ProceduralJsVariable Lookup(ProceduralJsToken token)
    {
        for (int index = _scopes.Count - 1; index >= 0; index--)
            if (_scopes[index].TryGetValue(token.Text, out ProceduralJsVariable? variable)) return variable;
        if (_functions.Any(function => function.Name == token.Text))
            Fail($"Function '{token.Text}' must be called rather than used as a value.", token);
        Fail($"Unknown variable '{token.Text}'.", token);
        return new(ProceduralJsType.Number, false);
    }

    private ProceduralJsType ElementType(ProceduralJsType type, ProceduralJsToken token) => type switch
    {
        ProceduralJsType.NumberArray => ProceduralJsType.Number,
        ProceduralJsType.StringArray => ProceduralJsType.String,
        ProceduralJsType.BooleanArray => ProceduralJsType.Boolean,
        _ => FailType("Indexing requires an initialized array.", token)
    };

    private ProceduralJsType FailType(string message, ProceduralJsToken token)
    {
        Fail(message, token);
        return ProceduralJsType.Number;
    }

    private static string CType(ProceduralJsType type) => type switch
    {
        ProceduralJsType.Number => "double",
        ProceduralJsType.String => "const char *",
        ProceduralJsType.Boolean => "int",
        _ => throw new InvalidOperationException("Array element type expected.")
    };

    private static string VariableName(string name) => "js_" + Sanitize(name);
    private static string FunctionName(string name) => "js_fn_" + Sanitize(name);
    private static string Sanitize(string name)
    {
        StringBuilder result = new();
        foreach (char character in name) result.Append(char.IsLetterOrDigit(character) || character == '_' ? character : '_');
        return result.ToString();
    }

    private static string ParameterList(IReadOnlyList<string> parameters) => parameters.Count == 0
        ? "void"
        : string.Join(", ", parameters.Select(name => "double " + VariableName(name)));

    private static string ToCString(ProceduralJsToken token)
    {
        string contents = token.Text[1..^1];
        if (token.Text[0] == '\'') contents = contents.Replace("\\'", "'", StringComparison.Ordinal);
        StringBuilder result = new("\"");
        for (int index = 0; index < contents.Length; index++)
        {
            char character = contents[index];
            if (character != '\\' || index + 1 >= contents.Length) { result.Append(character == '"' ? "\\\"" : character.ToString()); continue; }
            char escaped = contents[++index];
            result.Append(escaped switch
            {
                'n' => "\\n", 'r' => "\\r", 't' => "\\t", 'b' => "\\b", 'f' => "\\f", 'v' => "\\v", '0' => "\\0",
                '\\' => "\\\\", '"' => "\\\"", '/' => "/", _ => "\\" + escaped
            });
        }
        return result.Append('"').ToString();
    }

    private static IReadOnlyList<IReadOnlyList<ProceduralJsToken>> SplitTopLevel(IReadOnlyList<ProceduralJsToken> tokens, string delimiter)
    {
        List<IReadOnlyList<ProceduralJsToken>> parts = [];
        int start = 0, parentheses = 0, brackets = 0, braces = 0;
        for (int index = 0; index < tokens.Count; index++)
        {
            string text = tokens[index].Text;
            if (text == delimiter && parentheses == 0 && brackets == 0 && braces == 0)
            {
                parts.Add(tokens.Skip(start).Take(index - start).ToArray());
                start = index + 1;
                continue;
            }
            if (text == "(") parentheses++;
            else if (text == ")") parentheses--;
            else if (text == "[") brackets++;
            else if (text == "]") brackets--;
            else if (text == "{") braces++;
            else if (text == "}") braces--;
        }
        parts.Add(tokens.Skip(start).ToArray());
        return parts;
    }

    private IReadOnlyList<ProceduralJsToken> ReadUntilStatementEnd()
    {
        List<ProceduralJsToken> tokens = [];
        int parentheses = 0, brackets = 0;
        while (!AtEnd)
        {
            if (parentheses == 0 && brackets == 0 && (Is(";") || Is("}"))) break;
            ProceduralJsToken token = Take();
            tokens.Add(token);
            if (token.Text == "(") parentheses++;
            else if (token.Text == ")") parentheses--;
            else if (token.Text == "[") brackets++;
            else if (token.Text == "]") brackets--;
        }
        if (tokens.Count == 0) Fail("Expected a statement.", Current);
        return tokens;
    }

    private List<ProceduralJsToken> ReadUntilTopLevel(string terminator)
    {
        List<ProceduralJsToken> tokens = [];
        int parentheses = 0, brackets = 0, braces = 0;
        while (!AtEnd)
        {
            if (parentheses == 0 && brackets == 0 && braces == 0 && Is(terminator)) break;
            ProceduralJsToken token = Take();
            tokens.Add(token);
            if (token.Text == "(") parentheses++;
            else if (token.Text == ")") parentheses--;
            else if (token.Text == "[") brackets++;
            else if (token.Text == "]") brackets--;
            else if (token.Text == "{") braces++;
            else if (token.Text == "}") braces--;
        }
        if (AtEnd) Fail($"Expected '{terminator}'.", Current);
        return tokens;
    }

    private int FindMatching(IReadOnlyList<ProceduralJsToken> tokens, int openIndex, string open, string close)
    {
        int depth = 0;
        for (int index = openIndex; index < tokens.Count; index++)
        {
            if (tokens[index].Text == open) depth++;
            else if (tokens[index].Text == close && --depth == 0) return index;
        }
        Fail($"Expected matching '{close}'.", tokens[openIndex]);
        return -1;
    }

    private void RequireHelper(string name) => _helpers.Add(name);
    private void PushScope() => _scopes.Add(new(StringComparer.Ordinal));
    private void PopScope() => _scopes.RemoveAt(_scopes.Count - 1);
    private void OptionalSemicolon() { if (Is(";")) Advance(); }
    private void WriteLine(string line) => _output.Append(' ', _indent * 4).AppendLine(line);
    private ProceduralJsToken ExpectIdentifier(string message) { if (Current.Kind != ProceduralJsTokenKind.Identifier) Fail(message, Current); return Take(); }
    private ProceduralJsToken Expect(string text) { if (!Is(text)) Fail($"Expected '{text}'.", Current); return Take(); }
    private bool Is(string text) => Current.Text == text;
    private bool AtEnd => _position >= _end || Current.Kind == ProceduralJsTokenKind.End;
    private ProceduralJsToken Current => _tokens[Math.Min(_position, _tokens.Count - 1)];
    private ProceduralJsToken Take() { ProceduralJsToken token = Current; Advance(); return token; }
    private void Advance() { if (_position < _tokens.Count - 1) _position++; }

    private void Fail(string message, ProceduralJsToken token) => throw new LanguageSyntaxException(new(message, token.Line, token.Column));

    private static IReadOnlyList<ProceduralJsToken> Lex(string source)
    {
        List<ProceduralJsToken> tokens = [];
        int index = 0, line = 1, column = 1;
        while (index < source.Length)
        {
            char character = source[index];
            if (char.IsWhiteSpace(character))
            {
                if (character == '\n') { line++; column = 1; } else column++;
                index++;
                continue;
            }
            if (character == '/' && index + 1 < source.Length && source[index + 1] == '/')
            {
                while (index < source.Length && source[index] != '\n') { index++; column++; }
                continue;
            }
            if (character == '/' && index + 1 < source.Length && source[index + 1] == '*')
            {
                int startLine = line, startColumn = column;
                index += 2; column += 2;
                bool closed = false;
                while (index < source.Length)
                {
                    if (source[index] == '*' && index + 1 < source.Length && source[index + 1] == '/') { index += 2; column += 2; closed = true; break; }
                    if (source[index++] == '\n') { line++; column = 1; } else column++;
                }
                if (!closed) throw new LanguageSyntaxException(new("Unterminated comment.", startLine, startColumn));
                continue;
            }
            int start = index, tokenLine = line, tokenColumn = column;
            if (char.IsLetter(character) || character is '_' or '$')
            {
                index++; column++;
                while (index < source.Length && (char.IsLetterOrDigit(source[index]) || source[index] is '_' or '$')) { index++; column++; }
                tokens.Add(new(source[start..index], ProceduralJsTokenKind.Identifier, tokenLine, tokenColumn));
                continue;
            }
            if (char.IsDigit(character) || character == '.' && index + 1 < source.Length && char.IsDigit(source[index + 1]))
            {
                index++;
                while (index < source.Length && char.IsDigit(source[index])) index++;
                if (index < source.Length && source[index] == '.') { index++; while (index < source.Length && char.IsDigit(source[index])) index++; }
                if (index < source.Length && source[index] is 'e' or 'E')
                {
                    index++;
                    if (index < source.Length && source[index] is '+' or '-') index++;
                    int exponentStart = index;
                    while (index < source.Length && char.IsDigit(source[index])) index++;
                    if (exponentStart == index) throw new LanguageSyntaxException(new("Malformed numeric exponent.", tokenLine, tokenColumn));
                }
                column += index - start;
                tokens.Add(new(source[start..index], ProceduralJsTokenKind.Number, tokenLine, tokenColumn));
                continue;
            }
            if (character is '\'' or '"')
            {
                char quote = character;
                index++; column++;
                bool closed = false;
                while (index < source.Length)
                {
                    char value = source[index++]; column++;
                    if (value == '\\' && index < source.Length) { index++; column++; continue; }
                    if (value == quote) { closed = true; break; }
                    if (value == '\n') { line++; column = 1; }
                }
                if (!closed) throw new LanguageSyntaxException(new("Unterminated string.", tokenLine, tokenColumn));
                tokens.Add(new(source[start..index], ProceduralJsTokenKind.String, tokenLine, tokenColumn));
                continue;
            }
            string op = character.ToString();
            if (index + 2 < source.Length && source.Substring(index, 3) is "===" or "!==") op = source.Substring(index, 3);
            else if (index + 1 < source.Length && source.Substring(index, 2) is "=>" or "==" or "!=" or "<=" or ">=" or "&&" or "||" or "+=" or "-=" or "*=" or "/=" or "%=" or "++" or "--") op = source.Substring(index, 2);
            tokens.Add(new(op, ProceduralJsTokenKind.Symbol, tokenLine, tokenColumn));
            index += op.Length; column += op.Length;
        }
        tokens.Add(new("<end>", ProceduralJsTokenKind.End, line, column));
        return tokens;
    }
}
