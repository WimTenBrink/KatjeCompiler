namespace CobolCore;

public sealed class CobolLanguageCore : ILanguageCore
{
    private static readonly string[] Words = [
        "IDENTIFICATION", "DIVISION", "PROGRAM-ID", "DATA", "WORKING-STORAGE", "SECTION", "PROCEDURE", "PIC", "PICTURE",
        "VALUE", "IS", "DISPLAY", "ACCEPT", "MOVE", "TO", "COMPUTE", "ADD", "SUBTRACT", "FROM", "MULTIPLY", "BY",
        "DIVIDE", "INTO", "IF", "ELSE", "END-IF", "STOP", "RUN", "GOBACK", "CONTINUE", "WITH", "NO", "ADVANCING", "CALL", "USING", "RETURNING"
    ];
    private static readonly SyntaxHighlightingRule[] Rules = [
        new(@"\b(IDENTIFICATION|DIVISION|PROGRAM-ID|DATA|WORKING-STORAGE|SECTION|PROCEDURE|PIC|PICTURE|VALUE|IS|TO|FROM|BY|INTO|IF|ELSE|END-IF|STOP|RUN|GOBACK|CONTINUE|WITH|NO|ADVANCING)\b", SyntaxTokenCategory.Keyword),
        new(@"\b(DISPLAY|ACCEPT|MOVE|COMPUTE|ADD|SUBTRACT|MULTIPLY|DIVIDE)\b", SyntaxTokenCategory.Function),
        new(@"\b(01|77|9(?:\(\d+\))?(?:V9(?:\(\d+\))?)?|X(?:\(\d+\))?|A(?:\(\d+\))?)\b", SyntaxTokenCategory.Type),
        new(@"\b\d+(?:\.\d+)?\b", SyntaxTokenCategory.Number),
        new("'(?:''|[^'])*'|\"(?:\"\"|[^\"])*\"", SyntaxTokenCategory.String),
        new(@"\*>.*$", SyntaxTokenCategory.Comment)
    ];

    public string Id => "cobol";
    public string Name => "COBOL";
    public IReadOnlyList<string> SourceExtensions => [".cob", ".cbl"];
    public IReadOnlyList<string> CompletionWords => Words;
    public IReadOnlyList<SyntaxHighlightingRule> HighlightingRules => Rules;

    public string GenerateC(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new Translator(source).Translate();
    }

    public string GetManualMarkdown()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("CobolCore.Manual.md")
            ?? throw new InvalidOperationException("The COBOL language manual resource is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private sealed class Translator
    {
        private sealed record Variable(string Name, string CName, bool IsString, string? GroupName = null, int StringCapacity = 4096, string SqlType = "REAL");
        private sealed record DatabaseOptions(string TableName, string? PrimaryKey, string? ForeignKeyField, string? ReferencedTable, string? ReferencedColumn);
        private sealed class RecordGroup(string name, string cName, DatabaseOptions? database)
        {
            public string Name { get; } = name;
            public string CName { get; } = cName;
            public DatabaseOptions? Database { get; } = database;
            public List<Variable> Fields { get; } = [];
        }
        private enum TokenKind { Word, Number, String, Symbol }
        private readonly record struct Token(TokenKind Kind, string Text, int Line, int Column);
        private static readonly Regex GroupPattern = new(@"^\s*01\s+(?<name>[A-Z][A-Z0-9-]*)\s*\.\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex DeclarationPattern = new(
            @"^\s*(?<level>01|05|77)\s+(?<name>[A-Z][A-Z0-9-]*)\s+(?:PIC|PICTURE)\s+(?<picture>(?:X|A)(?:\(\d+\))?|S?9(?:\(\d+\))?(?:V9(?:\(\d+\))?)?)\s*(?:VALUE\s+(?:IS\s+)?(?<value>.+?))?\s*\.?\s*$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private readonly string _source;
        private readonly List<Variable> _variables = [];
        private readonly Dictionary<string, Variable> _variablesByName = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<RecordGroup> _recordGroups = [];
        private RecordGroup? _currentGroup;
        private DatabaseOptions? _pendingDatabase;
        private readonly StringBuilder _body = new();
        private readonly List<(Variable Variable, string Value)> _initializers = [];
        private int _indent = 1;
        private int _ifDepth;
        private bool _lastStatementTerminatesProgram;

        public Translator(string source) => _source = source;

        public string Translate()
        {
            bool inProcedure = false;
            string[] lines = _source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
            for (int index = 0; index < lines.Length; index++)
            {
                int lineNumber = index + 1;
                Match databaseDirective = Regex.Match(lines[index], @"^\s*\*>\s*\$DATABASE\s+(?<options>.+?)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (databaseDirective.Success) { _pendingDatabase = ParseDatabaseOptions(databaseDirective.Groups["options"].Value, lineNumber); continue; }
                string line = RemoveComment(lines[index]).Trim();
                if (line.Length == 0) continue;
                if (!inProcedure)
                {
                    if (Regex.IsMatch(line, @"^PROCEDURE\s+DIVISION\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    {
                        inProcedure = true;
                        continue;
                    }
                    Match group = GroupPattern.Match(line);
                    if (group.Success) { AddRecordGroup(group.Groups["name"].Value, lineNumber); continue; }
                    Match declaration = DeclarationPattern.Match(line);
                    if (declaration.Success) { AddVariable(declaration, lineNumber); continue; }
                    if (Regex.IsMatch(line, @"^\d{2}\s+", RegexOptions.CultureInvariant))
                        Fail("Expected an elementary PIC item or a level-01 group containing level-05 fields.", lineNumber, 1);
                    continue;
                }
                if (Regex.IsMatch(line, @"^END\s+PROGRAM\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) continue;
                if (Regex.IsMatch(line, @"^[A-Z0-9-]+\s+SECTION\s*\.?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) continue;
                TranslateStatement(line, lineNumber);
            }

            if (!inProcedure) Fail("Expected PROCEDURE DIVISION.", Math.Max(1, lines.Length), 1);
            if (_ifDepth != 0) Fail("An IF statement is missing END-IF.", lines.Length, 1);

            var output = new StringBuilder();
            output.AppendLine("/* Generated by the KatjeCompiler COBOL translator. */");
            output.AppendLine("int main(void) {");
            string body = _body.ToString();
            foreach (RecordGroup group in _recordGroups.Where(group => body.Contains(group.CName + ".", StringComparison.Ordinal) ||
                _initializers.Any(initializer => string.Equals(initializer.Variable.GroupName, group.Name, StringComparison.OrdinalIgnoreCase))))
            {
                output.Append("    struct ").Append(group.CName).AppendLine(" {");
                foreach (Variable field in group.Fields)
                {
                    string memberName = field.CName[(field.CName.LastIndexOf('.') + 1)..];
                    output.Append("        ").AppendLine(field.IsString ? $"char {memberName}[{field.StringCapacity}];" : $"double {memberName};");
                }
                output.Append("    } ").Append(group.CName).AppendLine(" = {0};");
            }
            foreach (Variable variable in _variables.Where(variable => variable.GroupName is null))
                output.Append("    ").AppendLine(variable.IsString ? $"char {variable.CName}[{variable.StringCapacity}] = {{0}};" : $"double {variable.CName} = 0;");
            foreach ((Variable variable, string value) in _initializers)
                output.Append("    snprintf(").Append(variable.CName).Append(", sizeof ").Append(variable.CName).Append(", \"%s\", ")
                    .Append(EscapeCString(value)).AppendLine(");");
            output.Append(_body);
            if (!_lastStatementTerminatesProgram) output.AppendLine("    return 0;");
            output.AppendLine("}");
            return output.ToString();
        }

        private void AddRecordGroup(string sourceName, int line)
        {
            string cName = "cob_" + sourceName.ToLowerInvariant().Replace('-', '_');
            if (_recordGroups.Any(group => group.Name.Equals(sourceName, StringComparison.OrdinalIgnoreCase)) || _variablesByName.ContainsKey(sourceName))
                Fail($"Duplicate data name '{sourceName}'.", line, 1);
            if (_pendingDatabase is { PrimaryKey: not null } options && !Regex.IsMatch(options.PrimaryKey, @"^[A-Z][A-Z0-9-]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                Fail("Database primary-key names must be COBOL data names.", line, 1);
            _currentGroup = new RecordGroup(sourceName, cName, _pendingDatabase);
            _recordGroups.Add(_currentGroup);
            _pendingDatabase = null;
        }

        private void AddVariable(Match declaration, int line)
        {
            string sourceName = declaration.Groups["name"].Value;
            string level = declaration.Groups["level"].Value;
            if (level == "05" && _currentGroup is null) Fail("A level-05 item must belong to a level-01 group.", line, 1);
            if (level != "05") _currentGroup = null;
            string fieldName = "cob_" + sourceName.ToLowerInvariant().Replace('-', '_');
            string cName = level == "05" ? _currentGroup!.CName + "." + fieldName : fieldName;
            string picture = declaration.Groups["picture"].Value;
            bool isString = picture.StartsWith('X') || picture.StartsWith('A');
            int stringCapacity = isString ? (int.TryParse(Regex.Match(picture, @"\((?<count>\d+)\)").Groups["count"].Value, out int width) ? width : 1) + 1 : 0;
            string sqlType = isString ? "TEXT" : picture.Contains('V') || picture.Contains('v') ? "REAL" : "INTEGER";
            if (_variablesByName.ContainsKey(sourceName)) Fail($"Duplicate data name '{sourceName}'.", line, 1);
            var variable = new Variable(sourceName, cName, isString, level == "05" ? _currentGroup!.Name : null, stringCapacity, sqlType);
            _variables.Add(variable);
            _variablesByName.Add(sourceName, variable);
            if (level == "05") _currentGroup!.Fields.Add(variable);

            string initialValue = declaration.Groups["value"].Value.Trim();
            if (initialValue.Length == 0) return;
            if (isString)
            {
                if (!TryParseString(initialValue, out string value)) Fail("String PIC items require a quoted VALUE literal.", line, 1);
                _initializers.Add((variable, value));
                return;
            }
            if (!double.TryParse(initialValue, NumberStyles.Float, CultureInfo.InvariantCulture, out double numericValue))
                Fail("Numeric PIC items require a numeric VALUE literal.", line, 1);
            _body.Append("    ").Append(cName).Append(" = ").Append(numericValue.ToString("R", CultureInfo.InvariantCulture)).AppendLine(";");
        }

        private static DatabaseOptions ParseDatabaseOptions(string text, int line)
        {
            Match options = Regex.Match(text,
                @"^TABLE=(?<table>[A-Z_][A-Z0-9_]*)(?:\s+PRIMARYKEY=(?<pk>[A-Z][A-Z0-9-]*))?(?:\s+FOREIGNKEY=(?<fk>[A-Z][A-Z0-9-]*)\s+REFERENCES=(?<tableRef>[A-Z_][A-Z0-9_]*)\((?<columnRef>[A-Z][A-Z0-9-]*)\))?$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!options.Success) Fail("Use *> $DATABASE TABLE=name [PRIMARYKEY=field] [FOREIGNKEY=field REFERENCES=table(column)].", line, 1);
            return new DatabaseOptions(options.Groups["table"].Value, NullIfEmpty(options.Groups["pk"].Value),
                NullIfEmpty(options.Groups["fk"].Value), NullIfEmpty(options.Groups["tableRef"].Value), NullIfEmpty(options.Groups["columnRef"].Value));

            static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;
        }

        private static string CreateTableSql(RecordGroup group)
        {
            DatabaseOptions database = group.Database!;
            if (group.Fields.Count == 0) throw new InvalidOperationException($"Database record '{group.Name}' must declare at least one level-05 field.");
            var columns = group.Fields.Select(field => $"\"{field.Name}\" {field.SqlType}").ToList();
            if (database.PrimaryKey is { } primaryKey)
            {
                Variable? key = group.Fields.FirstOrDefault(field => field.Name.Equals(primaryKey, StringComparison.OrdinalIgnoreCase));
                if (key is null) throw new InvalidOperationException($"Database primary-key field '{primaryKey}' was not declared in COBOL record '{group.Name}'.");
                columns[group.Fields.IndexOf(key)] += " PRIMARY KEY";
            }
            if (database.ForeignKeyField is { } foreignKey)
            {
                if (!group.Fields.Any(field => field.Name.Equals(foreignKey, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException($"Database foreign-key field '{foreignKey}' was not declared in COBOL record '{group.Name}'.");
                columns.Add($"FOREIGN KEY(\"{foreignKey}\") REFERENCES \"{database.ReferencedTable}\"(\"{database.ReferencedColumn}\")");
            }
            return $"CREATE TABLE IF NOT EXISTS \"{database.TableName}\" ({string.Join(", ", columns)});";
        }

        private void TranslateStatement(string statement, int line)
        {
            statement = RemoveTrailingPeriod(statement.Trim());
            if (statement.Length == 0) return;
            List<Token> tokens = Tokenize(statement, line);
            if (tokens.Count == 0) return;
            _lastStatementTerminatesProgram = false;
            string keyword = tokens[0].Text.ToUpperInvariant();
            switch (keyword)
            {
                case "DISPLAY": TranslateDisplay(tokens, line); break;
                case "ACCEPT": TranslateAccept(tokens, line); break;
                case "MOVE": TranslateMove(tokens, line); break;
                case "COMPUTE": TranslateCompute(tokens, line); break;
                case "ADD": TranslateArithmetic(tokens, line, "TO", "+"); break;
                case "SUBTRACT": TranslateArithmetic(tokens, line, "FROM", "-"); break;
                case "MULTIPLY": TranslateArithmetic(tokens, line, "BY", "*"); break;
                case "DIVIDE": TranslateArithmetic(tokens, line, "INTO", "/"); break;
                case "IF": TranslateIf(tokens, line); break;
                case "ELSE":
                    RequireCount(tokens, 1, line, "ELSE takes no operands.");
                    if (_ifDepth == 0) Fail("ELSE has no matching IF.", line, tokens[0].Column);
                    _indent--;
                    AppendLine("} else {");
                    _indent++;
                    break;
                case "END-IF":
                    RequireCount(tokens, 1, line, "END-IF takes no operands.");
                    if (_ifDepth == 0) Fail("END-IF has no matching IF.", line, tokens[0].Column);
                    _indent--;
                    AppendLine("}");
                    _ifDepth--;
                    break;
                case "STOP":
                    if (tokens.Count != 2 || !tokens[1].Text.Equals("RUN", StringComparison.OrdinalIgnoreCase)) Fail("Expected STOP RUN.", line, tokens[0].Column);
                    _lastStatementTerminatesProgram = true;
                    AppendLine("return 0;");
                    break;
                case "GOBACK":
                    RequireCount(tokens, 1, line, "GOBACK takes no operands.");
                    _lastStatementTerminatesProgram = true;
                    AppendLine("return 0;");
                    break;
                case "CONTINUE":
                    RequireCount(tokens, 1, line, "CONTINUE takes no operands.");
                    AppendLine(";");
                    break;
                case "CALL": TranslateCall(tokens, line); break;
                default: Fail($"Unsupported COBOL statement '{tokens[0].Text}'.", line, tokens[0].Column); break;
            }
        }

        private void TranslateCall(IReadOnlyList<Token> tokens, int line)
        {
            if (tokens.Count < 2 || tokens[1].Kind != TokenKind.String) Fail("CALL requires a quoted runtime function name.", line, tokens[0].Column);
            string name = tokens[1].Text.ToUpperInvariant();
            var functions = new Dictionary<string, (string Api, string Parameters)>(StringComparer.OrdinalIgnoreCase)
            {
                ["SQLITE-OPEN"] = ("rb_sqlite_open", "S"), ["SQLITE-EXEC"] = ("rb_sqlite_exec", "S"), ["SQLITE-QUERY"] = ("rb_sqlite_query", "S"),
                ["SQLITE-CLOSE"] = ("rb_sqlite_close", ""), ["SQLITE-PREPARE"] = ("rb_sqlite_prepare", "S"),
                ["SQLITE-BIND-INT"] = ("rb_sqlite_bind_int", "NNN"), ["SQLITE-BIND-DOUBLE"] = ("rb_sqlite_bind_double", "NND"),
                ["SQLITE-BIND-TEXT"] = ("rb_sqlite_bind_text", "NNS"), ["SQLITE-STEP"] = ("rb_sqlite_step", "N"),
                ["SQLITE-COLUMN-INT"] = ("rb_sqlite_column_int", "NN"), ["SQLITE-COLUMN-DOUBLE"] = ("rb_sqlite_column_double", "NN"),
                ["SQLITE-COLUMN-TEXT"] = ("rb_sqlite_column_text_copy", "NNSN"), ["SQLITE-FINALIZE"] = ("rb_sqlite_finalize", "N"),
                ["SQLITE-LAST-ERROR"] = ("rb_sqlite_last_error", ""), ["SQLITE-LAST-INSERT-ROWID"] = ("rb_sqlite_last_insert_rowid", ""),
                ["HANDLE-CREATE"] = ("rb_handle_create", "N"), ["HANDLE-COUNT"] = ("rb_handle_count", "N"),
                ["HANDLE-CLEAR"] = ("rb_handle_clear", "N"), ["HANDLE-DESTROY"] = ("rb_handle_destroy", "N"),
                ["HANDLE-SET-SS"] = ("rb_handle_set_ss", "NSS"), ["HANDLE-SET-SI"] = ("rb_handle_set_si", "NSN"),
                ["HANDLE-SET-IS"] = ("rb_handle_set_is", "NNS"), ["HANDLE-SET-II"] = ("rb_handle_set_ii", "NNN"),
                ["HANDLE-GET-SS"] = ("rb_handle_get_ss_copy", "NSSN"), ["HANDLE-GET-SI"] = ("rb_handle_get_si", "NS"),
                ["HANDLE-GET-IS"] = ("rb_handle_get_is_copy", "NNSN"), ["HANDLE-GET-II"] = ("rb_handle_get_ii", "NN"),
                ["HANDLE-DELETE-STRING"] = ("rb_handle_delete_string", "NS"), ["HANDLE-DELETE-INTEGER"] = ("rb_handle_delete_integer", "NN"),
                ["HANDLE-HAS-STRING"] = ("rb_handle_has_string", "NS"), ["HANDLE-HAS-INTEGER"] = ("rb_handle_has_integer", "NN")
            };
            string[] statisticNames = ["DATA-CREATE", "DATA-ADD", "DATA-COUNT", "DATA-GET", "DATA-CLEAR", "DATA-DESTROY", "MEAN", "MEDIAN", "MODE", "TRIMMED-MEAN", "VARIANCE", "STD-DEV", "QUANTILE", "PERCENTILE", "IQR", "SKEWNESS", "KURTOSIS", "COVARIANCE", "PEARSON", "SPEARMAN", "LINEAR-REGRESSION", "REGRESSION-SLOPE", "REGRESSION-INTERCEPT", "REGRESSION-R-SQUARED", "POLY-FIT", "POLY-COEFFICIENT", "CURVE-FIT", "CURVE-PARAMETER", "INTERPOLATE", "T-TEST", "T-TEST-P-VALUE", "CHI-SQUARE-TEST", "CHI-SQUARE-P-VALUE", "PDF", "CDF", "PPF", "SAMPLE", "MOVING-AVERAGE", "AUTOCORRELATION", "QUADRATIC", "QUADRATIC-ROOT"];
            int[] statisticArities = [0,2,1,2,1,1,1,1,1,2,2,2,2,2,1,1,1,3,2,2,2,0,0,0,3,1,4,1,4,2,0,2,0,3,3,3,3,2,2,3,1];
            for (int i = 0; i < statisticNames.Length; i++)
                functions.Add("STAT-" + statisticNames[i], ("rb_stat_" + statisticNames[i].ToLowerInvariant().Replace('-', '_'), i == 26 ? "SNNN" : new string('N', statisticArities[i])));
            if (!functions.TryGetValue(name, out var function)) Fail($"Unknown SQLite or StatisticCore runtime call '{tokens[1].Text}'.", line, tokens[1].Column);
            int returningIndex = FindWord(tokens, "RETURNING", 2);
            int usingIndex = FindWord(tokens, "USING", 2);
            var arguments = new List<Token>();
            if (usingIndex >= 0)
            {
                int end = returningIndex >= 0 ? returningIndex : tokens.Count;
                for (int index = usingIndex + 1; index < end; index++) if (tokens[index].Text != ",") arguments.Add(tokens[index]);
            }
            if (arguments.Count != function.Parameters.Length) Fail($"{tokens[1].Text} expects {function.Parameters.Length} USING operand(s).", line, tokens[1].Column);
            var emittedArguments = new List<string>(arguments.Count);
            for (int index = 0; index < arguments.Count; index++)
            {
                Token argument = arguments[index];
                char expected = function.Parameters[index];
                if (expected == 'S')
                {
                    if (argument.Kind == TokenKind.String) emittedArguments.Add(EscapeCString(argument.Text));
                    else if (argument.Kind == TokenKind.Word) emittedArguments.Add(RequireStringVariable(argument, line).CName);
                    else Fail("This SQLite argument must be a quoted string or text data-name.", line, argument.Column);
                }
                else
                {
                    if (argument.Kind == TokenKind.Number) emittedArguments.Add(NormalizeNumber(argument.Text));
                    else if (argument.Kind == TokenKind.Word && (TryStatisticConstant(argument.Text) ?? TryHandleConstant(argument.Text)) is { } constant) emittedArguments.Add(constant);
                    else if (argument.Kind == TokenKind.Word) emittedArguments.Add(RequireNumericVariable(argument, line).CName);
                    else Fail("This runtime argument must be numeric.", line, argument.Column);
                }
            }
            if (returningIndex >= 0 && (returningIndex != tokens.Count - 2 || tokens[^1].Kind != TokenKind.Word))
                Fail("RETURNING must be followed by one numeric data-name.", line, tokens[returningIndex].Column);
            Variable? returnTarget = returningIndex >= 0 ? RequireNumericVariable(tokens[^1], line) : null;
            string call = $"{function.Api}({string.Join(", ", emittedArguments)})";
            if (returnTarget is not null) AppendLine($"{returnTarget.CName} = {call};");
            else AppendLine(call + ";");
            if (name == "SQLITE-OPEN")
                foreach (RecordGroup group in _recordGroups.Where(group => group.Database is not null))
                    AppendLine(returnTarget is null
                        ? $"if (rb_sqlite_last_error() == SQLITE_OK) rb_sqlite_exec({EscapeCString(CreateTableSql(group))});"
                        : $"if ({returnTarget.CName} && rb_sqlite_exec({EscapeCString(CreateTableSql(group))}) != SQLITE_OK) {returnTarget.CName} = 0;");
        }

        private static string? TryStatisticConstant(string name) => name.ToUpperInvariant() switch
        {
            "STAT-NORMAL" => "STAT_NORMAL",
            "STAT-BINOMIAL" => "STAT_BINOMIAL",
            "STAT-POISSON" => "STAT_POISSON",
            _ => null
        };

        private static string? TryHandleConstant(string name) => name.ToUpperInvariant() switch
        {
            "HANDLE-STRING-STRING" => "1",
            "HANDLE-STRING-INTEGER" => "2",
            "HANDLE-INTEGER-STRING" => "3",
            "HANDLE-INTEGER-INTEGER" => "4",
            _ => null
        };

        private Variable RequireStringVariable(Token token, int line)
        {
            Variable variable = FindVariable(token, line);
            if (!variable.IsString) Fail($"Data name '{token.Text}' is not text.", line, token.Column);
            return variable;
        }

        private void TranslateDisplay(IReadOnlyList<Token> tokens, int line)
        {
            int end = tokens.Count;
            bool noAdvancing = end >= 3 && tokens[^3].Text.Equals("WITH", StringComparison.OrdinalIgnoreCase) &&
                tokens[^2].Text.Equals("NO", StringComparison.OrdinalIgnoreCase) && tokens[^1].Text.Equals("ADVANCING", StringComparison.OrdinalIgnoreCase);
            if (noAdvancing) end -= 3;
            for (int index = 1; index < end; index++)
            {
                Token token = tokens[index];
                if (token.Text == ",") continue;
                if (token.Kind == TokenKind.String)
                    AppendLine($"rb_console_write_text({EscapeCString(token.Text)});");
                else if (token.Kind == TokenKind.Number)
                    AppendLine($"rb_console_write_number({NormalizeNumber(token.Text)});");
                else if (token.Kind == TokenKind.Word)
                {
                    Variable variable = FindVariable(token, line);
                    AppendLine(variable.IsString
                        ? $"rb_console_write_text({variable.CName});"
                        : $"rb_console_write_number({variable.CName});");
                }
                else Fail("DISPLAY supports quoted literals, data names, and numeric literals as operands.", line, token.Column);
            }
            if (!noAdvancing) AppendLine("rb_console_newline();");
        }

        private void TranslateAccept(IReadOnlyList<Token> tokens, int line)
        {
            if (tokens.Count != 2 || tokens[1].Kind != TokenKind.Word) Fail("Expected ACCEPT followed by one data name.", line, tokens[0].Column);
            Variable variable = FindVariable(tokens[1], line);
            AppendLine(variable.IsString
                ? $"if (!rb_console_read_line({variable.CName}, sizeof {variable.CName})) {variable.CName}[0] = 0;"
                : $"if (!rb_console_read_number(&{variable.CName})) {variable.CName} = 0;");
        }

        private void TranslateMove(IReadOnlyList<Token> tokens, int line)
        {
            int toIndex = FindWord(tokens, "TO", 1);
            if (toIndex != 2 || toIndex != tokens.Count - 2 || tokens[^1].Kind != TokenKind.Word)
                Fail("Expected MOVE value TO data-name.", line, tokens[0].Column);
            Token source = tokens[1];
            Variable target = FindVariable(tokens[^1], line);
            if (target.IsString)
            {
                string value = source.Kind switch
                {
                    TokenKind.String => EscapeCString(source.Text),
                    TokenKind.Word when FindVariable(source, line).IsString => FindVariable(source, line).CName,
                    _ => throw Error("MOVE to a string item requires a string literal or string data name.", line, source.Column)
                };
                AppendLine($"snprintf({target.CName}, sizeof {target.CName}, \"%s\", {value});");
            }
            else
            {
                string value = source.Kind switch
                {
                    TokenKind.Number => NormalizeNumber(source.Text),
                    TokenKind.Word when !FindVariable(source, line).IsString => FindVariable(source, line).CName,
                    _ => throw Error("MOVE to a numeric item requires a numeric literal or numeric data name.", line, source.Column)
                };
                AppendLine($"{target.CName} = {value};");
            }
        }

        private void TranslateCompute(IReadOnlyList<Token> tokens, int line)
        {
            if (tokens.Count < 4 || tokens[1].Kind != TokenKind.Word || tokens[2].Text != "=")
                Fail("Expected COMPUTE data-name = numeric-expression.", line, tokens[0].Column);
            Variable target = FindVariable(tokens[1], line);
            if (target.IsString) Fail("COMPUTE target must be numeric.", line, tokens[1].Column);
            AppendLine($"{target.CName} = {EmitExpression(tokens.Skip(3).ToArray(), line)};");
        }

        private void TranslateArithmetic(IReadOnlyList<Token> tokens, int line, string separator, string operation)
        {
            int separatorIndex = FindWord(tokens, separator, 1);
            if (separatorIndex != 2 || separatorIndex != tokens.Count - 2 || tokens[1].Kind is not (TokenKind.Number or TokenKind.Word) || tokens[^1].Kind != TokenKind.Word)
                Fail($"Expected {tokens[0].Text} value {separator} data-name.", line, tokens[0].Column);
            Variable target = FindVariable(tokens[^1], line);
            if (target.IsString) Fail($"{tokens[0].Text} target must be numeric.", line, tokens[^1].Column);
            string operand = tokens[1].Kind == TokenKind.Number
                ? NormalizeNumber(tokens[1].Text)
                : RequireNumericVariable(tokens[1], line).CName;
            AppendLine($"{target.CName} {operation}= {operand};");
        }

        private void TranslateIf(IReadOnlyList<Token> tokens, int line)
        {
            if (tokens.Count != 4 || tokens[1].Kind != TokenKind.Word || tokens[3].Kind is not (TokenKind.Number or TokenKind.Word))
                Fail("IF supports a numeric data name, one comparison operator, and a numeric literal or data name.", line, tokens[0].Column);
            Variable left = RequireNumericVariable(tokens[1], line);
            string right = tokens[3].Kind == TokenKind.Number
                ? NormalizeNumber(tokens[3].Text)
                : RequireNumericVariable(tokens[3], line).CName;
            string comparison = tokens[2].Text switch
            {
                "=" => "==", "<" => "<", ">" => ">", "<=" => "<=", ">=" => ">=", "<>" => "!=",
                _ => throw Error("Unsupported IF comparison operator.", line, tokens[2].Column)
            };
            AppendLine($"if ({left.CName} {comparison} {right}) {{");
            _indent++;
            _ifDepth++;
        }

        private string EmitExpression(IReadOnlyList<Token> tokens, int line)
        {
            if (tokens.Count == 0) Fail("Expected a numeric expression.", line, 1);
            var output = new StringBuilder();
            foreach (Token token in tokens)
            {
                if (token.Kind == TokenKind.Number) output.Append(NormalizeNumber(token.Text));
                else if (token.Kind == TokenKind.Word) output.Append(RequireNumericVariable(token, line).CName);
                else if (token.Text is "+" or "-" or "*" or "/" or "(" or ")") output.Append(token.Text);
                else Fail("Unsupported token in numeric expression.", line, token.Column);
                output.Append(' ');
            }
            return output.ToString();
        }

        private Variable RequireNumericVariable(Token token, int line)
        {
            Variable variable = FindVariable(token, line);
            if (variable.IsString) Fail($"Data name '{token.Text}' is not numeric.", line, token.Column);
            return variable;
        }

        private Variable FindVariable(Token token, int line) => _variablesByName.TryGetValue(token.Text, out Variable? variable)
            ? variable
            : throw Error($"Data name '{token.Text}' is not declared.", line, token.Column);

        private void AppendLine(string text)
        {
            _body.Append(' ', _indent * 4).AppendLine(text);
        }

        private static List<Token> Tokenize(string text, int line)
        {
            var tokens = new List<Token>();
            for (int index = 0; index < text.Length;)
            {
                char current = text[index];
                if (char.IsWhiteSpace(current)) { index++; continue; }
                int start = index;
                if (current is '\'' or '"')
                {
                    char quote = current;
                    index++;
                    var value = new StringBuilder();
                    bool closed = false;
                    while (index < text.Length)
                    {
                        if (text[index] == quote)
                        {
                            if (index + 1 < text.Length && text[index + 1] == quote) { value.Append(quote); index += 2; continue; }
                            index++;
                            closed = true;
                            break;
                        }
                        value.Append(text[index++]);
                    }
                    if (!closed) throw Error("Unterminated COBOL string literal.", line, start + 1);
                    tokens.Add(new Token(TokenKind.String, value.ToString(), line, start + 1));
                    continue;
                }
                if (char.IsAsciiDigit(current))
                {
                    index++;
                    while (index < text.Length && char.IsAsciiDigit(text[index])) index++;
                    if (index + 1 < text.Length && text[index] == '.' && char.IsAsciiDigit(text[index + 1]))
                    {
                        index++;
                        while (index < text.Length && char.IsAsciiDigit(text[index])) index++;
                    }
                    if (index < text.Length && text[index] is 'e' or 'E')
                    {
                        int exponentStart = index++;
                        if (index < text.Length && text[index] is '+' or '-') index++;
                        int exponentDigits = index;
                        while (index < text.Length && char.IsAsciiDigit(text[index])) index++;
                        if (exponentDigits == index) index = exponentStart;
                    }
                    tokens.Add(new Token(TokenKind.Number, text[start..index], line, start + 1));
                    continue;
                }
                if (char.IsAsciiLetter(current))
                {
                    index++;
                    while (index < text.Length && (char.IsAsciiLetterOrDigit(text[index]) || text[index] == '-')) index++;
                    tokens.Add(new Token(TokenKind.Word, text[start..index], line, start + 1));
                    continue;
                }
                if (current is '<' or '>')
                {
                    index++;
                    if (index < text.Length && (text[index] == '=' || current == '<' && text[index] == '>')) index++;
                    tokens.Add(new Token(TokenKind.Symbol, text[start..index], line, start + 1));
                    continue;
                }
                if (current is '.' or ',' or '=' or '+' or '-' or '*' or '/' or '(' or ')')
                {
                    index++;
                    tokens.Add(new Token(TokenKind.Symbol, current.ToString(), line, start + 1));
                    continue;
                }
                throw Error($"Unexpected character '{current}'.", line, start + 1);
            }
            return tokens;
        }

        private static string RemoveComment(string line)
        {
            char quote = '\0';
            for (int index = 0; index < line.Length; index++)
            {
                char current = line[index];
                if (quote != '\0')
                {
                    if (current == quote)
                    {
                        if (index + 1 < line.Length && line[index + 1] == quote) { index++; continue; }
                        quote = '\0';
                    }
                }
                else if (current is '\'' or '"') quote = current;
                else if (current == '*' && index + 1 < line.Length && line[index + 1] == '>') return line[..index];
            }
            return line;
        }

        private static string RemoveTrailingPeriod(string statement)
        {
            if (!statement.EndsWith(".", StringComparison.Ordinal)) return statement;
            char quote = '\0';
            for (int index = 0; index < statement.Length - 1; index++)
            {
                if (quote != '\0')
                {
                    if (statement[index] == quote)
                    {
                        if (index + 1 < statement.Length - 1 && statement[index + 1] == quote) index++;
                        else quote = '\0';
                    }
                }
                else if (statement[index] is '\'' or '"') quote = statement[index];
            }
            return quote == '\0' ? statement[..^1].TrimEnd() : statement;
        }

        private static int FindWord(IReadOnlyList<Token> tokens, string word, int start)
        {
            for (int index = start; index < tokens.Count; index++)
                if (tokens[index].Kind == TokenKind.Word && tokens[index].Text.Equals(word, StringComparison.OrdinalIgnoreCase)) return index;
            return -1;
        }

        private static void RequireCount(IReadOnlyList<Token> tokens, int count, int line, string message)
        {
            if (tokens.Count != count) Fail(message, line, tokens[0].Column);
        }

        private static string NormalizeNumber(string value) =>
            double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                ? number.ToString("R", CultureInfo.InvariantCulture)
                : throw new FormatException($"Invalid COBOL numeric literal '{value}'.");

        private static bool TryParseString(string value, out string parsed)
        {
            parsed = string.Empty;
            if (value.Length < 2 || value[0] is not ('\'' or '"') || value[^1] != value[0]) return false;
            char quote = value[0];
            parsed = value[1..^1].Replace(new string(quote, 2), quote.ToString(), StringComparison.Ordinal);
            return true;
        }

        private static string EscapeCString(string value) => "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal).Replace("\t", "\\t", StringComparison.Ordinal) + "\"";

        private static LanguageSyntaxException Error(string message, int line, int column) => new(new LanguageDiagnostic(message, line, column));
        private static void Fail(string message, int line, int column) => throw Error(message, line, column);
    }
}
