namespace SqlCore;

public sealed class SqlLanguageCore : ILanguageCore
{
    private static readonly string[] Words =
    [
        "STREAM", "CSV", "TSV", "DECLARE", "SET", "IF", "THEN", "ELSE", "END IF", "WHILE", "DO", "END WHILE",
        "SELECT", "FROM", "WHERE", "GROUP BY", "HAVING", "ORDER BY", "ASC", "DESC", "LIMIT", "TO", "TABLE", "HEADER",
        "COUNT", "SUM", "AVG", "MIN", "MAX", "PRINT", "AND", "OR", "NOT", "AS", "INTEGER", "REAL", "TEXT"
    ];

    private static readonly SyntaxHighlightingRule[] Rules =
    [
        new(@"\b(STREAM|CSV|TSV|HEADER|DECLARE|SET|IF|THEN|ELSE|END|WHILE|DO|SELECT|FROM|WHERE|GROUP|BY|HAVING|ORDER|ASC|DESC|LIMIT|TO|TABLE|PRINT|AND|OR|NOT|AS)\b", SyntaxTokenCategory.Keyword),
        new(@"\b(INTEGER|INT|REAL|FLOAT|TEXT|STRING)\b", SyntaxTokenCategory.Type),
        new(@"\b(COUNT|SUM|AVG|MIN|MAX)\s*(?=\()", SyntaxTokenCategory.Function),
        new(@"\b\d+(?:\.\d*)?(?:[eE][+-]?\d+)?", SyntaxTokenCategory.Number),
        new("\"(?:\\\\.|[^\"\\\\])*\"|'(?:\\\\.|[^'\\\\])*'", SyntaxTokenCategory.String),
        new(@"--.*$", SyntaxTokenCategory.Comment)
    ];

    public string Id => "sql-c11-bounded";
    public string Name => "SQL (bounded CSV/TSV pipeline subset)";
    public IReadOnlyList<string> SourceExtensions => [".sql"];
    public IReadOnlyList<string> CompletionWords => Words;
    public IReadOnlyList<SyntaxHighlightingRule> HighlightingRules => Rules;

    public string GenerateC(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        SqlProgram program = new SqlParser(source).Parse();
        return new SqlCEmitter(program).Generate();
    }

    public string GetManualMarkdown()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("SqlCore.Manual.md")
            ?? throw new InvalidOperationException("The SQL language manual resource is missing.");
        using StreamReader reader = new(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}

internal enum SqlTokenKind { Identifier, Number, String, Symbol, End }
internal sealed record SqlToken(string Text, SqlTokenKind Kind, int Line, int Column);
internal sealed record SqlField(string Name, string Type, int Index);
internal sealed record SqlStream(string Name, string Path, string Format, bool HasHeader, IReadOnlyList<SqlField> Fields);
internal sealed record SqlVariable(string Name, string Type, IReadOnlyList<SqlToken>? Initializer = null);
internal abstract record SqlStatement;
internal sealed record SqlDeclare(SqlVariable Variable) : SqlStatement;
internal sealed record SqlSet(string Name, IReadOnlyList<SqlToken> Value) : SqlStatement;
internal sealed record SqlPrint(IReadOnlyList<SqlToken> Value) : SqlStatement;
internal sealed record SqlIf(IReadOnlyList<SqlToken> Condition, IReadOnlyList<SqlStatement> Yes, IReadOnlyList<SqlStatement> No) : SqlStatement;
internal sealed record SqlWhile(IReadOnlyList<SqlToken> Condition, IReadOnlyList<SqlStatement> Body) : SqlStatement;
internal sealed record SqlProjection(string Expression, string Alias, string? Aggregate, string? Argument, bool IsStar, IReadOnlyList<SqlToken> Tokens);
internal sealed record SqlSelect(string StreamName, SqlToken StreamToken, IReadOnlyList<SqlProjection> Projection, IReadOnlyList<SqlToken> Where,
    IReadOnlyList<string> GroupBy, IReadOnlyList<SqlToken> GroupTokens, IReadOnlyList<SqlToken> Having, string? OrderBy, bool Descending, int? Limit, string Output, bool OutputHeader) : SqlStatement;
internal sealed record SqlProgram(SqlStream? Stream, IReadOnlyList<SqlVariable> Variables, IReadOnlyList<SqlStatement> Statements);

internal sealed class SqlParser
{
    private readonly IReadOnlyList<SqlToken> _tokens;
    private readonly List<SqlVariable> _variables = [];
    private SqlStream? _stream;
    private int _position;

    public SqlParser(string source) => _tokens = Lex(source);

    public SqlProgram Parse()
    {
        List<SqlStatement> statements = [];
        while (Current.Kind != SqlTokenKind.End)
        {
            if (Is(";")) { Advance(); continue; }
            if (IsWord("STREAM")) { ParseStream(); continue; }
            statements.Add(ParseStatement());
        }
        foreach (SqlStatement statement in Flatten(statements))
        {
            if (statement is not SqlSelect select) continue;
            if (_stream is null || !select.StreamName.Equals(_stream.Name, StringComparison.OrdinalIgnoreCase))
                Fail($"Unknown input stream '{select.StreamName}'.", select.StreamToken);
            SqlStream stream = _stream!;
            for (int groupIndex = 0; groupIndex < select.GroupBy.Count; groupIndex++)
                if (!stream.Fields.Any(field => field.Name.Equals(select.GroupBy[groupIndex], StringComparison.OrdinalIgnoreCase)))
                    Fail($"Unknown GROUP BY field '{select.GroupBy[groupIndex]}'.", select.GroupTokens[groupIndex]);
            foreach (SqlProjection item in select.Projection.Where(item => item.Aggregate is not null && !item.IsStar))
            {
                SqlField? field = stream.Fields.FirstOrDefault(value => value.Name.Equals(item.Argument, StringComparison.OrdinalIgnoreCase));
                if (field is null) Fail($"Unknown aggregate field '{item.Argument}'.", item.Tokens[2]);
                if (item.Aggregate is not "COUNT" && field!.Type == "TEXT") Fail($"{item.Aggregate} requires a numeric field.", item.Tokens[2]);
            }
        }
        return new(_stream, _variables, statements);
    }

    private SqlStatement ParseStatement()
    {
        if (IsWord("DECLARE")) return ParseDeclare();
        if (IsWord("SET")) return ParseSet();
        if (IsWord("PRINT")) return ParsePrint();
        if (IsWord("IF")) return ParseIf();
        if (IsWord("WHILE")) return ParseWhile();
        if (IsWord("SELECT")) return ParseSelect();
        Fail("Expected STREAM, DECLARE, SET, IF, WHILE, SELECT, or PRINT.", Current);
        throw new InvalidOperationException("The SQL parser failed to report an unsupported statement.");
    }

    private void ParseStream()
    {
        SqlToken start = Take();
        if (_stream is not null) Fail("Only one STREAM declaration is supported.", start);
        string name = ReadIdentifier("Expected stream name.").Text;
        string path = string.Empty;
        string format;
        bool hasHeader;
        List<SqlField> fields;

        if (Is("("))
        {
            fields = ParseStreamFields();
            ExpectWord("FROM");
            SqlToken pathToken = Take();
            if (pathToken.Kind != SqlTokenKind.String) Fail("STREAM FROM requires STDIN or a quoted file path.", pathToken);
            path = Unquote(pathToken.Text);
            ExpectWord("FORMAT");
            format = ReadIdentifier("Expected CSV or TSV format.").Text.ToUpperInvariant();
            hasHeader = IsWord("HEADER");
            if (hasHeader) Advance();
        }
        else
        {
            ExpectWord("FROM");
            SqlToken source = ReadIdentifier("Expected STDIN after STREAM FROM.");
            if (!source.Text.Equals("STDIN", StringComparison.OrdinalIgnoreCase)) Fail("STREAM source must be STDIN.", source);
            ExpectWord("FORMAT");
            format = ReadIdentifier("Expected CSV or TSV format.").Text.ToUpperInvariant();
            hasHeader = IsWord("HEADER");
            if (hasHeader) Advance();
            fields = ParseStreamFields();
        }

        if (format is not ("CSV" or "TSV")) Fail("Stream format must be CSV or TSV.", Previous);
        Expect(";");
        _stream = new(name, path, format, hasHeader, fields);
    }

    private List<SqlField> ParseStreamFields()
    {
        Expect("(");
        List<SqlField> fields = [];
        while (!Is(")"))
        {
            SqlToken field = ReadIdentifier("Expected a field name in STREAM schema.");
            string type = ReadIdentifier("Expected field type INTEGER, REAL, or TEXT.").Text.ToUpperInvariant();
            if (type is not ("INTEGER" or "INT" or "REAL" or "FLOAT" or "TEXT" or "STRING")) Fail("Field type must be INTEGER, REAL, or TEXT.", Previous);
            if (fields.Any(existing => existing.Name.Equals(field.Text, StringComparison.OrdinalIgnoreCase))) Fail($"Duplicate field '{field.Text}'.", field);
            fields.Add(new(field.Text, NormalizeType(type), fields.Count));
            if (!Is(")")) Expect(",");
        }
        if (fields.Count == 0) Fail("STREAM requires at least one field.", Current);
        Expect(")");
        return fields;
    }

    private SqlStatement ParseDeclare()
    {
        Advance();
        SqlToken name = ReadIdentifier("Expected variable name after DECLARE.");
        if (name.Text.StartsWith('@')) name = name with { Text = name.Text[1..] };
        string type = ReadIdentifier("Expected variable type.").Text.ToUpperInvariant();
        if (type is not ("INTEGER" or "INT" or "REAL" or "FLOAT" or "TEXT" or "STRING")) Fail("Variable type must be INTEGER, REAL, or TEXT.", Previous);
        if (_variables.Any(value => value.Name.Equals(name.Text, StringComparison.OrdinalIgnoreCase))) Fail($"Variable '{name.Text}' is already declared.", name);
        IReadOnlyList<SqlToken>? initializer = null;
        if (Is("="))
        {
            Advance();
            initializer = ReadExpression(";");
            if (initializer.Count == 0) Fail("DECLARE initializer requires an expression.", Current);
        }
        Expect(";");
        SqlVariable variable = new(name.Text, NormalizeType(type), initializer);
        _variables.Add(variable);
        return new SqlDeclare(variable);
    }

    private SqlStatement ParseSet()
    {
        Advance();
        SqlToken name = ReadIdentifier("Expected variable name after SET.");
        string key = name.Text.TrimStart('@');
        if (!_variables.Any(value => value.Name.Equals(key, StringComparison.OrdinalIgnoreCase))) Fail($"Variable '{key}' is not declared.", name);
        Expect("=");
        IReadOnlyList<SqlToken> value = ReadExpression(";");
        Expect(";");
        return new SqlSet(key, value);
    }

    private SqlStatement ParsePrint()
    {
        Advance();
        IReadOnlyList<SqlToken> value = ReadExpression(";");
        if (value.Count == 0) Fail("PRINT requires an expression.", Previous);
        Expect(";");
        return new SqlPrint(value);
    }

    private SqlStatement ParseIf()
    {
        Advance();
        IReadOnlyList<SqlToken> condition = ReadUntilWord("THEN");
        if (condition.Count == 0) Fail("IF requires a condition.", Previous);
        ExpectWord("THEN");
        List<SqlStatement> yes = ParseBlockUntil("ELSE", "END");
        List<SqlStatement> no = [];
        if (IsWord("ELSE")) { Advance(); no = ParseBlockUntil("END"); }
        ExpectWord("END"); ExpectWord("IF");
        if (Is(";")) Advance();
        return new SqlIf(condition, yes, no);
    }

    private SqlStatement ParseWhile()
    {
        Advance();
        IReadOnlyList<SqlToken> condition = ReadUntilWord("DO");
        if (condition.Count == 0) Fail("WHILE requires a condition.", Previous);
        ExpectWord("DO");
        List<SqlStatement> body = ParseBlockUntil("END");
        ExpectWord("END"); ExpectWord("WHILE");
        if (Is(";")) Advance();
        return new SqlWhile(condition, body);
    }

    private List<SqlStatement> ParseBlockUntil(params string[] stopWords)
    {
        List<SqlStatement> statements = [];
        while (Current.Kind != SqlTokenKind.End && !stopWords.Any(IsWord))
        {
            if (Is(";")) { Advance(); continue; }
            statements.Add(ParseStatement());
        }
        if (Current.Kind == SqlTokenKind.End) Fail($"Expected {string.Join(" or ", stopWords)} to close control block.", Current);
        return statements;
    }

    private SqlStatement ParseSelect()
    {
        Advance();
        List<SqlProjection> projection = [];
        while (true)
        {
            List<SqlToken> expression = ReadUntilTopLevel(",", "FROM");
            if (expression.Count == 0) Fail("SELECT requires at least one projection.", Current);
            string? alias = null;
            int asIndex = FindWord(expression, "AS");
            if (asIndex >= 0)
            {
                if (asIndex != expression.Count - 2 || expression[^1].Kind != SqlTokenKind.Identifier) Fail("AS must be followed by one projection alias.", expression[asIndex]);
                alias = expression[^1].Text;
                expression = expression.Take(asIndex).ToList();
            }
            projection.Add(ParseProjection(expression, alias));
            if (Is(",")) { Advance(); continue; }
            ExpectWord("FROM");
            break;
        }
        SqlToken streamToken = ReadIdentifier("Expected input stream name after FROM.");
        string streamName = streamToken.Text;
        IReadOnlyList<SqlToken> where = [];
        List<string> group = [];
        List<SqlToken> groupTokens = [];
        IReadOnlyList<SqlToken> having = [];
        string? order = null;
        bool desc = false;
        int? limit = null;
        string output = "TABLE";
        if (IsWord("WHERE")) { Advance(); where = ReadUntilClause("GROUP", "HAVING", "ORDER", "LIMIT", "TO"); }
        if (IsWord("GROUP"))
        {
            Advance(); ExpectWord("BY");
            do
            {
                SqlToken groupToken = ReadIdentifier("GROUP BY requires field names.");
                group.Add(groupToken.Text);
                groupTokens.Add(groupToken);
                if (!Is(",")) break;
                Advance();
            } while (true);
        }
        if (IsWord("HAVING")) { Advance(); having = ReadUntilClause("ORDER", "LIMIT", "TO"); }
        if (IsWord("ORDER"))
        {
            Advance(); ExpectWord("BY");
            order = ReadIdentifier("ORDER BY requires a projection name or field.").Text;
            if (IsWord("ASC")) Advance(); else if (IsWord("DESC")) { Advance(); desc = true; }
        }
        if (IsWord("LIMIT"))
        {
            Advance(); SqlToken amount = Take();
            int parsed = 0;
            if (amount.Kind != SqlTokenKind.Number || !int.TryParse(amount.Text, NumberStyles.None, CultureInfo.InvariantCulture, out parsed) || parsed < 0)
                Fail("LIMIT must be a non-negative integer literal.", amount);
            limit = parsed;
        }
        bool outputHeader = true;
        if (IsWord("TO"))
        {
            Advance();
            if (IsWord("STDOUT"))
            {
                Advance(); ExpectWord("FORMAT");
                output = ReadIdentifier("Expected CSV, TSV, or TABLE output.").Text.ToUpperInvariant();
                outputHeader = IsWord("HEADER");
                if (outputHeader) Advance();
            }
            else
            {
                output = ReadIdentifier("Expected STDOUT or CSV, TSV, or TABLE output.").Text.ToUpperInvariant();
            }
            if (output is not ("CSV" or "TSV" or "TABLE")) Fail("Output format must be CSV, TSV, or TABLE.", Previous);
        }
        Expect(";");
        if (group.Count > 4) Fail("GROUP BY supports up to four fields.", Previous);
        if (group.Count > 0 && projection.Any(item => item.Aggregate is null && !group.Any(value => value.Equals(item.Expression, StringComparison.OrdinalIgnoreCase))))
            Fail("Every non-aggregate projection in a grouped query must appear in GROUP BY.", Previous);
        if (group.Count == 0 && projection.Any(item => item.Aggregate is not null) && projection.Any(item => item.Aggregate is null))
            Fail("A non-grouped aggregate query cannot mix aggregate and non-aggregate projections.", Previous);
        if (group.Count > 0 && !projection.Any(item => item.Aggregate is not null)) Fail("GROUP BY requires at least one aggregate projection.", Previous);
        if (having.Count > 0 && !projection.Any(item => item.Aggregate is not null)) Fail("HAVING requires an aggregate projection.", Previous);
        if (order is not null && !projection.Any(item => item.Alias.Equals(order, StringComparison.OrdinalIgnoreCase) || item.Expression.Equals(order, StringComparison.OrdinalIgnoreCase)))
            Fail("ORDER BY must name a selected projection or alias.", Previous);
        return new SqlSelect(streamName, streamToken, projection, where, group, groupTokens, having, order, desc, limit, output, outputHeader);
    }

    private SqlProjection ParseProjection(IReadOnlyList<SqlToken> expression, string? alias)
    {
        if (expression.Count == 4 && expression[0].Kind == SqlTokenKind.Identifier && expression[1].Text == "(" && expression[3].Text == ")")
        {
            string function = expression[0].Text.ToUpperInvariant();
            if (function is "COUNT" or "SUM" or "AVG" or "MIN" or "MAX")
            {
                bool star = expression[2].Text == "*";
                if (star && function != "COUNT") Fail("Only COUNT accepts '*'.", expression[2]);
                string argument = star ? "*" : expression[2].Text;
                if (!star && expression[2].Kind != SqlTokenKind.Identifier && expression[2].Kind != SqlTokenKind.Number)
                    Fail("Aggregate arguments are a field name or numeric literal in this subset.", expression[2]);
                return new(string.Join("", expression.Select(token => token.Text)), alias ?? $"{function.ToLowerInvariant()}_{argument.Replace('*', 'a')}", function, argument, star, expression);
            }
        }
        string text = string.Join("", expression.Select(token => token.Text));
        string inferred = alias ?? (expression.Count == 1 ? expression[0].Text.TrimStart('@') : $"column{expression[0].Line}_{expression[0].Column}");
        return new(text, inferred, null, null, false, expression);
    }

    private IReadOnlyList<SqlToken> ReadExpression(string ending) => ReadUntilTopLevel(ending);
    private IReadOnlyList<SqlToken> ReadUntilWord(string word)
    {
        List<SqlToken> values = [];
        int depth = 0;
        while (Current.Kind != SqlTokenKind.End)
        {
            if (depth == 0 && IsWord(word)) break;
            SqlToken token = Take();
            if (token.Text == "(") depth++;
            if (token.Text == ")") depth--;
            values.Add(token);
        }
        if (Current.Kind == SqlTokenKind.End) Fail($"Expected {word}.", Current);
        return values;
    }

    private IReadOnlyList<SqlToken> ReadUntilClause(params string[] clauses)
    {
        List<SqlToken> values = [];
        int depth = 0;
        while (Current.Kind != SqlTokenKind.End)
        {
            if (depth == 0 && clauses.Any(IsWord)) break;
            if (depth == 0 && Is(";")) break;
            SqlToken token = Take();
            if (token.Text == "(") depth++;
            if (token.Text == ")") depth--;
            values.Add(token);
        }
        return values;
    }

    private List<SqlToken> ReadUntilTopLevel(params string[] endings)
    {
        List<SqlToken> values = [];
        int depth = 0;
        while (Current.Kind != SqlTokenKind.End)
        {
            if (depth == 0 && (endings.Contains(Current.Text, StringComparer.OrdinalIgnoreCase) || endings.Any(IsWord))) break;
            SqlToken token = Take();
            if (token.Text == "(") depth++;
            if (token.Text == ")") depth--;
            if (depth < 0) Fail("Unexpected closing parenthesis.", token);
            values.Add(token);
        }
        if (depth != 0) Fail("Unclosed expression parenthesis.", Previous);
        return values;
    }

    private SqlToken ReadIdentifier(string message)
    {
        if (Current.Kind != SqlTokenKind.Identifier) Fail(message, Current);
        return Take();
    }

    private void ExpectWord(string word) { if (!IsWord(word)) Fail($"Expected {word}.", Current); Advance(); }
    private void Expect(string token) { if (!Is(token)) Fail($"Expected '{token}'.", Current); Advance(); }
    private bool Is(string text) => Current.Text.Equals(text, StringComparison.Ordinal);
    private bool IsWord(string text) => Current.Kind == SqlTokenKind.Identifier && Current.Text.Equals(text, StringComparison.OrdinalIgnoreCase);
    private static int FindWord(IReadOnlyList<SqlToken> tokens, string word) => tokens.ToList().FindIndex(token => token.Kind == SqlTokenKind.Identifier && token.Text.Equals(word, StringComparison.OrdinalIgnoreCase));
    private void Advance() { if (_position < _tokens.Count - 1) _position++; }
    private SqlToken Take() { SqlToken result = Current; Advance(); return result; }
    private SqlToken Current => _tokens[_position];
    private SqlToken Previous => _tokens[Math.Max(0, _position - 1)];
    private static string NormalizeType(string type) => type.ToUpperInvariant() switch { "INT" or "INTEGER" => "INTEGER", "FLOAT" or "REAL" => "REAL", _ => "TEXT" };
    private static string Unquote(string value) => value[1..^1].Replace("''", "'", StringComparison.Ordinal);
    private static IEnumerable<SqlStatement> Flatten(IEnumerable<SqlStatement> statements) => statements.SelectMany(statement => statement switch { SqlIf conditional => Flatten(conditional.Yes).Concat(Flatten(conditional.No)), SqlWhile loop => Flatten(loop.Body), _ => [statement] });
    private static void Fail(string message, SqlToken token) => throw new LanguageSyntaxException(new LanguageDiagnostic(message, token.Line, token.Column));

    private static IReadOnlyList<SqlToken> Lex(string source)
    {
        List<SqlToken> result = [];
        int i = 0, line = 1, column = 1;
        while (i < source.Length)
        {
            char ch = source[i];
            if (char.IsWhiteSpace(ch)) { if (ch == '\n') { i++; line++; column = 1; } else { i++; column++; } continue; }
            if (ch == '-' && i + 1 < source.Length && source[i + 1] == '-') { while (i < source.Length && source[i] != '\n') { i++; column++; } continue; }
            int start = i, tokenLine = line, tokenColumn = column;
            if (ch == '\'' || ch == '"')
            {
                char quote = ch; i++; column++; bool closed = false;
                while (i < source.Length)
                {
                    if (source[i] == quote)
                    {
                        if (i + 1 < source.Length && source[i + 1] == quote) { i += 2; column += 2; continue; }
                        i++; column++; closed = true; break;
                    }
                    if (source[i] == '\n') throw new LanguageSyntaxException(new LanguageDiagnostic("Unterminated string literal.", tokenLine, tokenColumn));
                    i++; column++;
                }
                if (!closed) throw new LanguageSyntaxException(new LanguageDiagnostic("Unterminated string literal.", tokenLine, tokenColumn));
                result.Add(new(source[start..i], SqlTokenKind.String, tokenLine, tokenColumn)); continue;
            }
            if (char.IsLetter(ch) || ch == '_' || ch == '@')
            {
                i++; column++;
                while (i < source.Length && (char.IsLetterOrDigit(source[i]) || source[i] == '_')) { i++; column++; }
                result.Add(new(source[start..i], SqlTokenKind.Identifier, tokenLine, tokenColumn)); continue;
            }
            if (char.IsDigit(ch))
            {
                i++; column++; while (i < source.Length && (char.IsDigit(source[i]) || source[i] == '.')) { i++; column++; }
                result.Add(new(source[start..i], SqlTokenKind.Number, tokenLine, tokenColumn)); continue;
            }
            string symbol = i + 1 < source.Length && source.Substring(i, 2) is "<>" or "!=" or "<=" or ">=" or "==" ? source.Substring(i, 2) : ch.ToString();
            i += symbol.Length; column += symbol.Length;
            if (!"(),;+-*/%=<>!".Contains(symbol, StringComparison.Ordinal)) throw new LanguageSyntaxException(new LanguageDiagnostic($"Unexpected character '{ch}'.", tokenLine, tokenColumn));
            result.Add(new(symbol, SqlTokenKind.Symbol, tokenLine, tokenColumn));
        }
        result.Add(new("<end>", SqlTokenKind.End, line, column));
        return result;
    }
}
