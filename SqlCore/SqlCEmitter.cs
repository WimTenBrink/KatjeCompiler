namespace SqlCore;

internal sealed class SqlCEmitter(SqlProgram program)
{
    private const int Capacity = 4096;
    private const int FieldWidth = 256;
    private readonly StringBuilder _code = new();
    private readonly List<SqlSelect> _selects = SqlCEmitter.GetSelects(program.Statements).ToList();
    private readonly Dictionary<string, SqlVariable> _variables = program.Variables.ToDictionary(value => value.Name, StringComparer.OrdinalIgnoreCase);
    private bool UsesStdio => _selects.Count > 0 || program.Variables.Any(variable => variable.Type == "TEXT");
    private bool UsesCsv => _selects.Any(select => select.Output == "CSV");
    private bool UsesStringFunctions => _selects.Any(select =>
        select.GroupBy.Any(name => !IsNumeric(program.Stream!.Fields[GetField(program.Stream, name)].Type)) ||
        HasStringComparison(select.Where) ||
        select.OrderBy is not null && !IsNumeric(select.Projection.First(item => item.Alias.Equals(select.OrderBy, StringComparison.OrdinalIgnoreCase) || item.Expression.Equals(select.OrderBy, StringComparison.OrdinalIgnoreCase)), program.Stream!));

    public string Generate()
    {
        if (UsesStdio) _code.AppendLine("#include <stdio.h>");
        if (_selects.Count > 0)
        {
            _code.AppendLine("#include <stdlib.h>");
            if (UsesStringFunctions) _code.AppendLine("#include <string.h>");
            _code.AppendLine();
            _code.AppendLine("static int __sql_split(char *s, char **fields, int capacity, char delimiter)");
            _code.AppendLine("{");
            _code.AppendLine("    if (!s || !fields || capacity <= 0) return -1;");
            _code.AppendLine("    int count = 1;");
            _code.AppendLine("    int quoted = 0;");
            _code.AppendLine("    fields[0] = s;");
            _code.AppendLine("    char *write = s;");
            _code.AppendLine("    for (char *read = s; ; ++read)");
            _code.AppendLine("    {");
            _code.AppendLine("        char value = *read;");
            _code.AppendLine("        if (value == '\\\"')");
            _code.AppendLine("        {");
            _code.AppendLine("            if (quoted && read[1] == '\\\"') { *write++ = '\\\"'; ++read; }");
            _code.AppendLine("            else quoted = !quoted;");
            _code.AppendLine("            continue;");
            _code.AppendLine("        }");
            _code.AppendLine("        if (value == '\\0') { *write = '\\0'; return quoted ? -1 : count; }");
            _code.AppendLine("        if (!quoted && (value == delimiter || value == '\\r' || value == '\\n'))");
            _code.AppendLine("        {");
            _code.AppendLine("            if (value == delimiter)");
            _code.AppendLine("            {");
            _code.AppendLine("                if (count >= capacity) return -1;");
            _code.AppendLine("                *write++ = '\\0';");
            _code.AppendLine("                fields[count++] = write;");
            _code.AppendLine("                continue;");
            _code.AppendLine("            }");
            _code.AppendLine("            *write = '\\0';");
            _code.AppendLine("            return quoted ? -1 : count;");
            _code.AppendLine("        }");
            _code.AppendLine("        *write++ = value;");
            _code.AppendLine("    }");
            _code.AppendLine("}");
            if (UsesCsv)
            {
                _code.AppendLine("static void __sql_csv(const char *text)");
                _code.AppendLine("{");
                _code.AppendLine("    rb_console_write_text(\"\\\"\");");
                _code.AppendLine("    while (text && *text != '\\0')");
                _code.AppendLine("    {");
                _code.AppendLine("        if (*text == '\\\"') rb_console_write_text(\"\\\"\");");
                _code.AppendLine("        char character[2] = {*text++, '\\0'};");
                _code.AppendLine("        rb_console_write_text(character);");
                _code.AppendLine("    }");
                _code.AppendLine("    rb_console_write_text(\"\\\"\");");
                _code.AppendLine("}");
            }
        }
        foreach ((SqlSelect select, int index) in _selects.Select((select, index) => (select, index)))
        {
            int columnCount = select.Projection.Count;
            string suffix = index.ToString(CultureInfo.InvariantCulture);
            SqlStream stream = program.Stream ?? throw new InvalidOperationException("The validated SQL stream is missing.");
            _code.AppendLine($"struct __sql_input_{suffix}");
            _code.AppendLine("{");
            foreach (SqlField field in stream.Fields)
            {
                string declarator = field.Type switch
                {
                    "INTEGER" => $"long long __field_{field.Index};",
                    "REAL" => $"double __field_{field.Index};",
                    _ => $"char __field_{field.Index}[{FieldWidth}];"
                };
                _code.AppendLine($"    {declarator}");
            }
            _code.AppendLine("};");
            _code.AppendLine($"struct __sql_result_{suffix} {{ char value[{columnCount}][{FieldWidth}]; double number[{columnCount}]; }};");
            if (select.OrderBy is not null) EmitComparator(select, suffix);
        }
        _code.AppendLine();
        _code.AppendLine("int main(void)");
        _code.AppendLine("{");
        foreach (SqlVariable variable in program.Variables) EmitDeclaration(variable);
        foreach (SqlStatement statement in program.Statements) EmitStatement(statement);
        _code.AppendLine("    return 0;");
        _code.AppendLine("}");
        return _code.ToString();
    }

    private void EmitDeclaration(SqlVariable variable)
    {
        string name = CName(variable.Name);
        if (variable.Type == "TEXT")
        {
            _code.AppendLine($"    char {name}[{FieldWidth}] = {{0}};");
            if (variable.Initializer is { Count: > 0 })
                _code.AppendLine($"    (void)snprintf({name}, sizeof {name}, \"%s\", {Expression(variable.Initializer, null, null)});");
            _code.AppendLine($"    (void){name};");
        }
        else
        {
            string initialValue = variable.Initializer is { Count: > 0 } ? Expression(variable.Initializer, null, null) : "0.0";
            _code.AppendLine($"    double {name} = (double)({initialValue});");
            _code.AppendLine($"    (void){name};");
        }
    }

    private void EmitStatement(SqlStatement statement)
    {
        switch (statement)
        {
            case SqlDeclare:
                break;
            case SqlSet set:
                if (_variables[set.Name].Type == "TEXT")
                    _code.AppendLine($"    (void)snprintf({CName(set.Name)}, sizeof {CName(set.Name)}, \"%s\", {Expression(set.Value, null, null)});");
                else
                    _code.AppendLine($"    {CName(set.Name)} = (double)({Expression(set.Value, null, null)});");
                break;
            case SqlPrint print:
                EmitPrint(print);
                break;
            case SqlIf conditional:
                _code.AppendLine($"    if ({Expression(conditional.Condition, null, null)})");
                _code.AppendLine("    {");
                foreach (SqlStatement child in conditional.Yes) EmitStatementIndented(child, 2);
                if (conditional.No.Count == 0) _code.AppendLine("    }");
                else
                {
                    _code.AppendLine("    }");
                    _code.AppendLine("    else");
                    _code.AppendLine("    {");
                    foreach (SqlStatement child in conditional.No) EmitStatementIndented(child, 2);
                    _code.AppendLine("    }");
                }
                break;
            case SqlWhile loop:
                _code.AppendLine($"    while ({Expression(loop.Condition, null, null)})");
                _code.AppendLine("    {");
                foreach (SqlStatement child in loop.Body) EmitStatementIndented(child, 2);
                _code.AppendLine("    }");
                break;
            case SqlSelect select:
                EmitSelect(select);
                break;
        }
    }

    private void EmitStatementIndented(SqlStatement statement, int indent)
    {
        int before = _code.Length;
        EmitStatement(statement);
        if (indent == 1) return;
        string segment = _code.ToString(before, _code.Length - before);
        _code.Length = before;
        foreach (string line in segment.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries))
            _code.Append(' ', (indent - 1) * 4).AppendLine(line.TrimStart());
    }

    private void EmitPrint(SqlPrint print)
    {
        if (print.Value.Count == 1 && print.Value[0].Kind == SqlTokenKind.String)
            _code.AppendLine($"    rb_console_write_text({CString(Unquote(print.Value[0].Text))});");
        else if (print.Value.Count == 1 && print.Value[0].Kind == SqlTokenKind.Identifier &&
            _variables.TryGetValue(print.Value[0].Text.TrimStart('@'), out SqlVariable? variable) && variable.Type == "TEXT")
            _code.AppendLine($"    rb_console_write_text({CName(variable.Name)});");
        else
            _code.AppendLine($"    rb_console_write_number((double)({Expression(print.Value, null, null)}));");
        _code.AppendLine("    rb_console_newline();");
    }

    private void EmitSelect(SqlSelect select)
    {
        SqlStream stream = program.Stream ?? throw new InvalidOperationException("The validated SQL stream is missing.");
        if (select.Projection.Count > 8) throw new LanguageSyntaxException(new LanguageDiagnostic("SELECT supports at most eight projected columns.", 1, 1));
        string suffix = _selects.IndexOf(select).ToString(CultureInfo.InvariantCulture);
        int columnCount = select.Projection.Count;
        int aggregateCount = select.Projection.Count(item => item.Aggregate is not null);
        bool grouped = select.GroupBy.Count > 0 || aggregateCount > 0;
        _code.AppendLine("    {");
        if (stream.Path.Length == 0)
        {
            _code.AppendLine($"        int __owns_input_{suffix} = 0;");
        }
        else
        {
            _code.AppendLine($"        if (!rb_file_open(0, {CString(stream.Path)}, \"I\")) {{ rb_console_write_text(\"Unable to open SQL input stream.\\n\"); return 2; }}");
            _code.AppendLine($"        int __owns_input_{suffix} = 1;");
        }
        _code.AppendLine($"        char __line_{suffix}[8192];");
        _code.AppendLine($"        char *__fields_{suffix}[{stream.Fields.Count}];");
        if (stream.HasHeader) _code.AppendLine($"        int __header_{suffix} = 1;");
        _code.AppendLine($"        struct __sql_result_{suffix} *__rows_{suffix} = (struct __sql_result_{suffix} *)calloc({Capacity}u, sizeof * __rows_{suffix});");
        _code.AppendLine($"        if (__rows_{suffix} == NULL) {{ if (__owns_input_{suffix}) (void)rb_file_close(0); return 3; }}");
        _code.AppendLine($"        size_t __row_count_{suffix} = 0;");
        if (grouped)
        {
            int keys = Math.Max(1, select.GroupBy.Count);
            _code.AppendLine($"        struct __sql_group_{suffix} {{ char key[{keys}][{FieldWidth}]; double value[{Math.Max(1, aggregateCount)}]; double count[{Math.Max(1, aggregateCount)}]; int initialized[{Math.Max(1, aggregateCount)}]; }};");
            _code.AppendLine($"        struct __sql_group_{suffix} *__groups_{suffix} = (struct __sql_group_{suffix} *)calloc({Capacity}u, sizeof * __groups_{suffix});");
            _code.AppendLine($"        if (__groups_{suffix} == NULL) {{ free(__rows_{suffix}); if (__owns_input_{suffix}) (void)rb_file_close(0); return 3; }}");
            _code.AppendLine($"        size_t __group_count_{suffix} = {(select.GroupBy.Count == 0 ? "1u" : "0u")};");
        }
        _code.AppendLine($"        while ((__owns_input_{suffix} ? rb_file_read_line(0, __line_{suffix}, sizeof __line_{suffix}) : rb_console_read_line(__line_{suffix}, sizeof __line_{suffix})) != 0)");
        _code.AppendLine("        {");
        if (stream.HasHeader) _code.AppendLine($"            if (__header_{suffix}) {{ __header_{suffix} = 0; continue; }}");
        _code.AppendLine($"            int __field_count_{suffix} = __sql_split(__line_{suffix}, __fields_{suffix}, {stream.Fields.Count}, {(stream.Format == "CSV" ? "','" : "'\\t'")});");
        _code.AppendLine($"            if (__field_count_{suffix} != {stream.Fields.Count}) continue;");
        _code.AppendLine($"            struct __sql_input_{suffix} __input_{suffix} = {{0}};");
        foreach (SqlField field in stream.Fields)
        {
            string target = InputField(suffix, field);
            string assignment = field.Type switch
            {
                "INTEGER" => $"{target} = strtoll(__fields_{suffix}[{field.Index}], NULL, 10);",
                "REAL" => $"{target} = strtod(__fields_{suffix}[{field.Index}], NULL);",
                _ => $"(void)snprintf({target}, sizeof {target}, \"%s\", __fields_{suffix}[{field.Index}]);"
            };
            _code.AppendLine($"            {assignment}");
        }
        _code.AppendLine($"            (void)__input_{suffix};");
        if (select.Where.Count > 0) _code.AppendLine($"            if (!({Expression(select.Where, stream, null, "__fields_" + suffix, suffix)})) continue;");
        if (grouped) EmitAggregateAccumulation(select, stream, suffix, aggregateCount);
        else EmitProjectionRow(select, stream, suffix, "__row_count_" + suffix, "__fields_" + suffix, null);
        _code.AppendLine("        }");
        _code.AppendLine($"        if (__owns_input_{suffix}) (void)rb_file_close(0);");
        if (grouped) EmitAggregateRows(select, stream, suffix, aggregateCount);
        if (select.OrderBy is not null) _code.AppendLine($"        qsort(__rows_{suffix}, __row_count_{suffix}, sizeof *__rows_{suffix}, __sql_compare_{suffix});");
        EmitOutput(select, suffix);
        _code.AppendLine($"        free(__rows_{suffix});");
        if (grouped) _code.AppendLine($"        free(__groups_{suffix});");
        _code.AppendLine("    }");
    }

    private void EmitProjectionRow(SqlSelect select, SqlStream stream, string suffix, string rowCount, string fields, IReadOnlyDictionary<string, string>? aggregateValues)
    {
        _code.AppendLine($"            if ({rowCount} >= {Capacity}u) {{ free(__rows_{suffix}); if (__owns_input_{suffix}) (void)rb_file_close(0); return 4; }}");
        foreach ((SqlProjection item, int index) in select.Projection.Select((item, index) => (item, index)))
        {
            if (item.Aggregate is not null)
            {
                _code.AppendLine($"            __rows_{suffix}[{rowCount}].number[{index}] = 0.0;");
                _code.AppendLine($"            (void)snprintf(__rows_{suffix}[{rowCount}].value[{index}], {FieldWidth}, \"0\");");
                continue;
            }
            string value = Expression(item.Tokens, stream, aggregateValues, fields, suffix);
            if (IsNumeric(item, stream))
            {
                _code.AppendLine($"            __rows_{suffix}[{rowCount}].number[{index}] = (double)({value});");
                _code.AppendLine($"            (void)snprintf(__rows_{suffix}[{rowCount}].value[{index}], {FieldWidth}, \"%.15g\", __rows_{suffix}[{rowCount}].number[{index}]);");
            }
            else
            {
                _code.AppendLine($"            (void)snprintf(__rows_{suffix}[{rowCount}].value[{index}], {FieldWidth}, \"%s\", {value});");
            }
        }
        _code.AppendLine($"            ++{rowCount};");
    }

    private void EmitAggregateAccumulation(SqlSelect select, SqlStream stream, string suffix, int aggregateCount)
    {
        if (select.GroupBy.Count == 0)
        {
            _code.AppendLine($"            size_t __g_{suffix} = 0u;");
        }
        else
        {
            _code.AppendLine($"            size_t __g_{suffix} = 0u;");
            _code.AppendLine($"            for (; __g_{suffix} < __group_count_{suffix}; ++__g_{suffix})");
            _code.AppendLine("            {");
            List<string> checks = [];
            for (int key = 0; key < select.GroupBy.Count; key++)
            {
                int field = GetField(stream, select.GroupBy[key]);
                checks.Add(IsNumeric(stream.Fields[field].Type)
                    ? $"strtod(__groups_{suffix}[__g_{suffix}].key[{key}], NULL) == (double){InputField(suffix, stream.Fields[field])}"
                    : $"strcmp(__groups_{suffix}[__g_{suffix}].key[{key}], {InputField(suffix, stream.Fields[field])}) == 0");
            }
            _code.AppendLine($"                if ({string.Join(" && ", checks)}) break;");
            _code.AppendLine("            }");
            _code.AppendLine($"            if (__g_{suffix} == __group_count_{suffix})");
            _code.AppendLine("            {");
            _code.AppendLine($"                if (__group_count_{suffix} >= {Capacity}u) {{ free(__groups_{suffix}); free(__rows_{suffix}); if (__owns_input_{suffix}) (void)rb_file_close(0); return 4; }}");
            for (int key = 0; key < select.GroupBy.Count; key++)
            {
                int field = GetField(stream, select.GroupBy[key]);
                string groupValue = InputField(suffix, stream.Fields[field]);
                string format = IsNumeric(stream.Fields[field].Type) ? "%.15g" : "%s";
                _code.AppendLine($"                (void)snprintf(__groups_{suffix}[__g_{suffix}].key[{key}], {FieldWidth}, {CString(format)}, {groupValue});");
            }
            _code.AppendLine($"                ++__group_count_{suffix};");
            _code.AppendLine("            }");
        }
        int aggregateIndex = 0;
        foreach (SqlProjection item in select.Projection.Where(value => value.Aggregate is not null))
        {
            string value = item.Aggregate == "COUNT" && item.IsStar ? "1.0" : AggregateArgument(item, stream, suffix);
            if (item.Aggregate == "COUNT")
            {
                if (!item.IsStar)
                {
                    int field = GetField(stream, item.Argument!);
                    if (stream.Fields[field].Type == "TEXT")
                        _code.AppendLine($"            if ({InputField(suffix, stream.Fields[field])}[0] != '\\0') __groups_{suffix}[__g_{suffix}].value[{aggregateIndex}] += 1.0;");
                    else
                        _code.AppendLine($"            __groups_{suffix}[__g_{suffix}].value[{aggregateIndex}] += 1.0;");
                }
                else _code.AppendLine($"            __groups_{suffix}[__g_{suffix}].value[{aggregateIndex}] += 1.0;");
            }
            else if (item.Aggregate is "SUM" or "AVG")
            {
                _code.AppendLine($"            __groups_{suffix}[__g_{suffix}].value[{aggregateIndex}] += (double)({value});");
                _code.AppendLine($"            __groups_{suffix}[__g_{suffix}].count[{aggregateIndex}] += 1.0;");
            }
            else
            {
                string op = item.Aggregate == "MIN" ? "<" : ">";
                _code.AppendLine($"            if (!__groups_{suffix}[__g_{suffix}].initialized[{aggregateIndex}] || (double)({value}) {op} __groups_{suffix}[__g_{suffix}].value[{aggregateIndex}]) __groups_{suffix}[__g_{suffix}].value[{aggregateIndex}] = (double)({value});");
                _code.AppendLine($"            __groups_{suffix}[__g_{suffix}].initialized[{aggregateIndex}] = 1;");
            }
            aggregateIndex++;
        }
    }

    private void EmitAggregateRows(SqlSelect select, SqlStream stream, string suffix, int aggregateCount)
    {
        _code.AppendLine($"        for (size_t __g_{suffix} = 0; __g_{suffix} < __group_count_{suffix}; ++__g_{suffix})");
        _code.AppendLine("        {");
        _code.AppendLine($"            if (__row_count_{suffix} >= {Capacity}u) {{ free(__groups_{suffix}); free(__rows_{suffix}); return 4; }}");
        Dictionary<string, string> aliasValues = new(StringComparer.OrdinalIgnoreCase);
        int aggregateIndex = 0;
        foreach (SqlProjection item in select.Projection.Where(value => value.Aggregate is not null))
        {
            string value = item.Aggregate switch
            {
                "AVG" => $"(__groups_{suffix}[__g_{suffix}].count[{aggregateIndex}] == 0.0 ? 0.0 : __groups_{suffix}[__g_{suffix}].value[{aggregateIndex}] / __groups_{suffix}[__g_{suffix}].count[{aggregateIndex}])",
                _ => $"__groups_{suffix}[__g_{suffix}].value[{aggregateIndex}]"
            };
            string name = $"__agg_{suffix}_{aggregateIndex}";
            _code.AppendLine($"            double {name} = {value};");
            aliasValues[item.Alias] = name;
            aliasValues[item.Expression] = name;
            aggregateIndex++;
        }
        if (select.Having.Count > 0) _code.AppendLine($"            if (!({Expression(select.Having, stream, aliasValues, null, suffix)})) continue;");
        _code.AppendLine($"            size_t __r_{suffix} = __row_count_{suffix};");
        foreach ((SqlProjection item, int index) in select.Projection.Select((item, index) => (item, index)))
        {
            if (item.Aggregate is not null)
            {
                string value = aliasValues[item.Alias];
                _code.AppendLine($"            __rows_{suffix}[__r_{suffix}].number[{index}] = {value};");
                _code.AppendLine($"            (void)snprintf(__rows_{suffix}[__r_{suffix}].value[{index}], {FieldWidth}, \"%.15g\", {value});");
            }
            else
            {
                int key = select.GroupBy.ToList().FindIndex(field => field.Equals(item.Expression, StringComparison.OrdinalIgnoreCase));
                if (key < 0) throw new LanguageSyntaxException(new LanguageDiagnostic("Grouped projections must select a GROUP BY field or aggregate.", 1, 1));
                int sourceField = GetField(stream, item.Expression);
                _code.AppendLine($"            (void)snprintf(__rows_{suffix}[__r_{suffix}].value[{index}], {FieldWidth}, \"%s\", __groups_{suffix}[__g_{suffix}].key[{key}]);");
                if (IsNumeric(stream.Fields[sourceField].Type))
                    _code.AppendLine($"            __rows_{suffix}[__r_{suffix}].number[{index}] = strtod(__groups_{suffix}[__g_{suffix}].key[{key}], NULL);");
            }
        }
        _code.AppendLine($"            ++__row_count_{suffix};");
        _code.AppendLine("        }");
    }

    private void EmitComparator(SqlSelect select, string suffix)
    {
        int column = select.Projection.ToList().FindIndex(item => item.Alias.Equals(select.OrderBy, StringComparison.OrdinalIgnoreCase) || item.Expression.Equals(select.OrderBy, StringComparison.OrdinalIgnoreCase));
        SqlProjection projection = select.Projection[column];
        bool numeric = projection.Aggregate is not null || program.Stream is not null && IsNumeric(projection, program.Stream);
        _code.AppendLine($"static int __sql_compare_{suffix}(const void *left, const void *right)");
        _code.AppendLine("{");
        _code.AppendLine($"    const struct __sql_result_{suffix} *first = (const struct __sql_result_{suffix} *)left;");
        _code.AppendLine($"    const struct __sql_result_{suffix} *second = (const struct __sql_result_{suffix} *)right;");
        if (numeric)
        {
            _code.AppendLine(select.Descending
                ? $"    if (first->number[{column}] > second->number[{column}]) return -1;"
                : $"    if (first->number[{column}] < second->number[{column}]) return -1;");
            _code.AppendLine(select.Descending
                ? $"    if (first->number[{column}] < second->number[{column}]) return 1;"
                : $"    if (first->number[{column}] > second->number[{column}]) return 1;");
            _code.AppendLine("    return 0;");
        }
        else
        {
            _code.AppendLine($"    int comparison = strcmp(first->value[{column}], second->value[{column}]);");
            _code.AppendLine(select.Descending
                ? "    return comparison < 0 ? 1 : comparison > 0 ? -1 : 0;"
                : "    return comparison < 0 ? -1 : comparison > 0 ? 1 : 0;");
        }
        _code.AppendLine("}");
    }

    private void EmitOutput(SqlSelect select, string suffix)
    {
        char separator = select.Output == "CSV" ? ',' : '\t';
        if (select.Output == "TABLE") separator = '\t';
        if (select.OutputHeader)
        {
            for (int i = 0; i < select.Projection.Count; i++)
            {
                if (i > 0) _code.AppendLine($"        rb_console_write_text({CString(separator.ToString())});");
                EmitOutputField(select.Output, CString(select.Projection[i].Alias));
            }
            _code.AppendLine("        rb_console_newline();");
        }
        _code.AppendLine($"        size_t __print_count_{suffix} = __row_count_{suffix};");
        if (select.Limit is int limit) _code.AppendLine($"        if (__print_count_{suffix} > {limit}u) __print_count_{suffix} = {limit}u;");
        _code.AppendLine($"        for (size_t __i_{suffix} = 0; __i_{suffix} < __print_count_{suffix}; ++__i_{suffix})");
        _code.AppendLine("        {");
        _code.AppendLine($"            size_t __r_{suffix} = __i_{suffix};");
        for (int i = 0; i < select.Projection.Count; i++)
        {
            if (i > 0) _code.AppendLine($"            rb_console_write_text({CString(separator.ToString())});");
            EmitOutputField(select.Output, $"__rows_{suffix}[__r_{suffix}].value[{i}]");
        }
        _code.AppendLine("            rb_console_newline();");
        _code.AppendLine("        }");
    }

    private void EmitOutputField(string format, string value)
    {
        if (format == "CSV") _code.AppendLine($"        __sql_csv({value});");
        else _code.AppendLine($"        rb_console_write_text({value});");
    }

    private string AggregateArgument(SqlProjection projection, SqlStream stream, string suffix)
    {
        if (projection.Argument is null) return "0.0";
        if (double.TryParse(projection.Argument, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) return projection.Argument;
        int field = GetField(stream, projection.Argument);
        return IsNumeric(stream.Fields[field].Type) ? $"(double){InputField(suffix, stream.Fields[field])}" : "0.0";
    }

    private string Expression(IReadOnlyList<SqlToken> tokens, SqlStream? stream, IReadOnlyDictionary<string, string>? aliases, string? fields = null, string? suffix = null)
    {
        StringBuilder result = new();
        for (int i = 0; i < tokens.Count; i++)
        {
            SqlToken token = tokens[i];
            string text = token.Text;
            if (token.Kind == SqlTokenKind.String)
            {
                result.Append(CString(Unquote(text)));
                continue;
            }
            if (token.Kind == SqlTokenKind.Identifier)
            {
                if (text.Equals("AND", StringComparison.OrdinalIgnoreCase)) { result.Append(" && "); continue; }
                if (text.Equals("OR", StringComparison.OrdinalIgnoreCase)) { result.Append(" || "); continue; }
                if (text.Equals("NOT", StringComparison.OrdinalIgnoreCase)) { result.Append('!'); continue; }
                if (aliases is not null && aliases.TryGetValue(text, out string? aliasValue)) { result.Append(aliasValue); continue; }
                string name = text.TrimStart('@');
                if (stream is not null && fields is not null)
                {
                    int field = GetField(stream, name);
                    if (field >= 0)
                    {
                        string inputField = InputField(suffix ?? "0", stream.Fields[field]);
                        if (i + 2 < tokens.Count && tokens[i + 2].Kind == SqlTokenKind.String && tokens[i + 1].Text is "=" or "<>" or "!=")
                        {
                            string op = tokens[i + 1].Text == "=" ? "==" : "!=";
                            result.Append($"(strcmp({inputField}, {CString(Unquote(tokens[i + 2].Text))}) {op} 0)");
                            i += 2;
                            continue;
                        }
                        result.Append(inputField);
                        continue;
                    }
                }
                if (_variables.TryGetValue(name, out SqlVariable? variable)) { result.Append(CName(variable.Name)); continue; }
                throw new LanguageSyntaxException(new LanguageDiagnostic($"Unknown field or variable '{text}'.", token.Line, token.Column));
            }
            result.Append(text switch { "=" => "==", "<>" => "!=", _ => text });
        }
        return result.ToString();
    }

    private string Expression(string expression, SqlStream? stream, IReadOnlyDictionary<string, string>? aliases, string? fields = null)
    {
        List<SqlToken> tokens = [];
        MatchCollection matches = Regex.Matches(expression, """'(?:''|[^'])*'|\"(?:\"\"|[^\"])*\"|@?[A-Za-z_][A-Za-z0-9_]*|(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?|<=|>=|<>|!=|==|[()+*/%=<>!-]""");
        foreach (Match match in matches)
        {
            string value = match.Value;
            SqlTokenKind kind = value.StartsWith('\'') || value.StartsWith('"') ? SqlTokenKind.String : char.IsDigit(value[0]) || value[0] == '.' ? SqlTokenKind.Number : char.IsLetter(value[0]) || value[0] == '@' ? SqlTokenKind.Identifier : SqlTokenKind.Symbol;
            tokens.Add(new(value, kind, 1, 1));
        }
        return Expression(tokens, stream, aliases, fields, "0");
    }

    private static bool IsNumeric(SqlProjection projection, SqlStream stream)
    {
        if (projection.Aggregate is not null) return true;
        if (projection.Tokens.Count == 1 && projection.Tokens[0].Kind == SqlTokenKind.Identifier)
        {
            int field = GetField(stream, projection.Tokens[0].Text);
            return field >= 0 && IsNumeric(stream.Fields[field].Type);
        }
        return projection.Tokens.Any(token => token.Kind == SqlTokenKind.Number) || projection.Tokens.Any(token => token.Text is "+" or "-" or "*" or "/");
    }

    private static bool IsNumeric(string type) => type is "INTEGER" or "REAL";
    private static string InputField(string suffix, SqlField field) => $"__input_{suffix}.__field_{field.Index}";
    private static bool HasStringComparison(IReadOnlyList<SqlToken> tokens) => tokens.Select((token, index) => (token, index)).Any(pair =>
        pair.token.Kind == SqlTokenKind.Identifier && pair.index + 2 < tokens.Count && tokens[pair.index + 2].Kind == SqlTokenKind.String && tokens[pair.index + 1].Text is "=" or "<>" or "!=");
    private static int GetField(SqlStream stream, string name) => stream.Fields.FirstOrDefault(field => field.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Index ?? -1;
    private static string CName(string name) => "__v_" + Regex.Replace(name, "[^A-Za-z0-9_]", "_");
    private static string CString(string value) => "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "\\r", StringComparison.Ordinal) + "\"";
    private static string CChar(char value) => value == '\t' ? "'\\t'" : value == '\'' ? "'\\\''" : $"'{value}'";
    private static string Unquote(string value) => value.Length >= 2 ? value[1..^1].Replace("''", "'", StringComparison.Ordinal).Replace("\"\"", "\"", StringComparison.Ordinal) : value;
    private static IEnumerable<SqlSelect> GetSelects(IEnumerable<SqlStatement> statements) => statements.SelectMany(statement => statement switch { SqlSelect select => [select], SqlIf conditional => GetSelects(conditional.Yes).Concat(GetSelects(conditional.No)), SqlWhile loop => GetSelects(loop.Body), _ => [] });
    private static bool Contains<T>(IEnumerable<SqlStatement> statements) where T : SqlStatement => statements.Any(statement => statement is T || statement switch { SqlIf conditional => Contains<T>(conditional.Yes) || Contains<T>(conditional.No), SqlWhile loop => Contains<T>(loop.Body), _ => false });
}
