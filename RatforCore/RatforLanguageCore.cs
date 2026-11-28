namespace RatforCore;

public sealed class RatforLanguageCore : ILanguageCore
{
    private static readonly string[] Words =
    [
        "define", "if", "else", "while", "for", "do", "switch", "case", "default", "break", "next",
        "continue", "return", "ARG_COUNT", "ARG", "JSON_READ_FILE", "JSON_WRITE_FILE", "JSON_GET_STRING", "JSON_GET_NUMBER",
        "JSON_GET_BOOLEAN", "JSON_ENCODE_STRING", "JSON_WRITE_STRING_FILE", "DATETIME_NOW", "DATETIME_FORMAT", "DATETIME_PARSE_ISO8601",
        "rb_console_write_text", "rb_console_write_integer", "rb_console_newline", "rb_console_read_number",
        "CRYPTO_BASE64_ENCODE", "CRYPTO_BASE64_DECODE", "CRYPTO_HEX_ENCODE", "CRYPTO_HEX_DECODE", "CRYPTO_SHA1", "CRYPTO_SHA224", "CRYPTO_SHA256", "CRYPTO_CRC32",
        "PARSE_INT64", "PARSE_UINT64", "FORMAT_INT64", "FORMAT_UINT64", "PARSE_REAL", "FORMAT_REAL", "PARSE_BOOLEAN", "BOOLEAN_TEXT",
        "STRING_LENGTH", "STRING_COPY", "STRING_CONCAT", "STRING_EQUALS", "STRING_UTF8_VALID", "REGEX_MATCH", "REGEX_SEARCH",
        "RANDOM_SEED", "RANDOM_UINT32", "RANDOM_RANGE", "RANDOM_REAL",
        ".lt.", ".le.", ".eq.", ".ne.", ".ge.", ".gt.", ".and.", ".or.", ".not."
    ];

    private static readonly SyntaxHighlightingRule[] Rules =
    [
        new(@"\b(define|if|else|while|for|do|switch|case|default|break|next|continue|return)\b", SyntaxTokenCategory.Keyword),
        new(@"\b(int|char|short|long|float|double|void|unsigned|signed|const|static)\b", SyntaxTokenCategory.Type),
        new(@"\b[A-Za-z_][A-Za-z0-9_]*\s*(?=\()", SyntaxTokenCategory.Function),
        new(@"(?:\b\d+(?:\.\d*)?(?:[eE][+-]?\d+)?|\.\d+(?:[eE][+-]?\d+)?)", SyntaxTokenCategory.Number),
        new("\"(?:\\\\.|[^\"\\\\])*\"|'(?:\\\\.|[^'\\\\])*'", SyntaxTokenCategory.String),
        new(@"//.*$|/\*[\s\S]*?\*/|#.*$", SyntaxTokenCategory.Comment),
        new(@"\.(?:lt|le|eq|ne|ge|gt|and|or|not)\.", SyntaxTokenCategory.Keyword)
    ];

    public string Id => "ratfor-c11";
    public string Name => "RATFOR (C11-translated subset)";
    public IReadOnlyList<string> SourceExtensions => [".rat", ".r"];
    public IReadOnlyList<string> CompletionWords => Words;
    public IReadOnlyList<SyntaxHighlightingRule> HighlightingRules => Rules;

    public string GenerateC(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new RatforTranslator(source).Translate();
    }

    public string GetManualMarkdown()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("RatforCore.Manual.md")
            ?? throw new InvalidOperationException("The RATFOR language manual resource is missing.");
        using StreamReader reader = new(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}

internal enum RatTokenKind { Identifier, Number, String, Character, Operator, NewLine, End }
internal sealed record RatToken(string Text, RatTokenKind Kind, int Line, int Column);

internal sealed class RatforTranslator
{
    private static readonly IReadOnlyDictionary<string, string> Operators = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [".lt."] = "<", [".le."] = "<=", [".eq."] = "==", [".ne."] = "!=",
        [".ge."] = ">=", [".gt."] = ">", [".and."] = "&&", [".or."] = "||", [".not."] = "!",
        [".true."] = "1", [".false."] = "0"
    };
    private static readonly IReadOnlyDictionary<string, (string CName, string Declaration)> Builtins = new Dictionary<string, (string, string)>(StringComparer.Ordinal)
    {
        ["ARG_COUNT"] = ("rb_args_count", "int rb_args_count(void);"), ["ARG"] = ("rb_args_get", "const char *rb_args_get(int);"),
        ["JSON_READ_FILE"] = ("rb_json_read_file", "int rb_json_read_file(const char *, char *, size_t);"),
        ["JSON_WRITE_FILE"] = ("rb_json_write_file", "int rb_json_write_file(const char *, const char *);"),
        ["JSON_GET_STRING"] = ("rb_json_get_string", "int rb_json_get_string(const char *, const char *, char *, size_t);"),
        ["JSON_GET_NUMBER"] = ("rb_json_get_number", "int rb_json_get_number(const char *, const char *, double *);"),
        ["JSON_GET_BOOLEAN"] = ("rb_json_get_boolean", "int rb_json_get_boolean(const char *, const char *, int *);"),
        ["JSON_ENCODE_STRING"] = ("rb_json_encode_string", "int rb_json_encode_string(const char *, char *, size_t);"),
        ["JSON_WRITE_STRING_FILE"] = ("rb_json_write_string_file", "int rb_json_write_string_file(const char *, const char *, const char *);"),
        ["DATETIME_NOW"] = ("rb_datetime_now", "double rb_datetime_now(void);"),
        ["KEYBOARD_READ_CHARACTER"] = ("rb_keyboard_read_character", "const char *rb_keyboard_read_character(void);"),
        ["DATETIME_FORMAT"] = ("rb_datetime_format", "int rb_datetime_format(double, const char *, char *, size_t, int);"),
        ["DATETIME_PARSE_ISO8601"] = ("rb_datetime_parse_iso8601", "int rb_datetime_parse_iso8601(const char *, double *);"),
        ["rb_console_write_text"] = ("rb_console_write_text", "void rb_console_write_text(const char *);"),
        ["rb_console_write_integer"] = ("rb_console_write_integer", "void rb_console_write_integer(int, int);"),
        ["rb_console_newline"] = ("rb_console_newline", "void rb_console_newline(void);"),
        ["rb_console_read_number"] = ("rb_console_read_number", "int rb_console_read_number(double *);"),
        ["CRYPTO_BASE64_ENCODE"] = ("rb_crypto_base64_encode", "int rb_crypto_base64_encode(const unsigned char *, size_t, char *, size_t);"),
        ["CRYPTO_BASE64_DECODE"] = ("rb_crypto_base64_decode", "int rb_crypto_base64_decode(const char *, unsigned char *, size_t, size_t *);"),
        ["CRYPTO_HEX_ENCODE"] = ("rb_crypto_hex_encode", "int rb_crypto_hex_encode(const unsigned char *, size_t, char *, size_t);"),
        ["CRYPTO_HEX_DECODE"] = ("rb_crypto_hex_decode", "int rb_crypto_hex_decode(const char *, unsigned char *, size_t, size_t *);"),
        ["CRYPTO_SHA1"] = ("rb_crypto_sha1", "int rb_crypto_sha1(const unsigned char *, size_t, char *, size_t);"),
        ["CRYPTO_SHA224"] = ("rb_crypto_sha224", "int rb_crypto_sha224(const unsigned char *, size_t, char *, size_t);"),
        ["CRYPTO_SHA256"] = ("rb_crypto_sha256", "int rb_crypto_sha256(const unsigned char *, size_t, char *, size_t);"),
        ["CRYPTO_CRC32"] = ("rb_crypto_crc32", "uint32_t rb_crypto_crc32(const unsigned char *, size_t);"),
        ["PARSE_INT64"] = ("rb_integer_parse_i64", "int rb_integer_parse_i64(const char *, int64_t *);"),
        ["PARSE_UINT64"] = ("rb_integer_parse_u64", "int rb_integer_parse_u64(const char *, uint64_t *);"),
        ["FORMAT_INT64"] = ("rb_integer_format_i64", "int rb_integer_format_i64(int64_t, char *, size_t);"),
        ["FORMAT_UINT64"] = ("rb_integer_format_u64", "int rb_integer_format_u64(uint64_t, char *, size_t);"),
        ["PARSE_REAL"] = ("rb_float_parse", "int rb_float_parse(const char *, double *);"),
        ["FORMAT_REAL"] = ("rb_float_format", "int rb_float_format(double, int, char *, size_t);"),
        ["PARSE_BOOLEAN"] = ("rb_boolean_parse", "int rb_boolean_parse(const char *, int *);"),
        ["BOOLEAN_TEXT"] = ("rb_boolean_format", "const char *rb_boolean_format(int);"),
        ["STRING_LENGTH"] = ("rb_string_length", "size_t rb_string_length(const char *);"),
        ["STRING_COPY"] = ("rb_string_copy", "int rb_string_copy(char *, size_t, const char *);"),
        ["STRING_CONCAT"] = ("rb_string_concat", "int rb_string_concat(char *, size_t, const char *, const char *);"),
        ["STRING_EQUALS"] = ("rb_string_equals", "int rb_string_equals(const char *, const char *);"),
        ["STRING_UTF8_VALID"] = ("rb_string_utf8_valid", "int rb_string_utf8_valid(const char *);"),
        ["REGEX_MATCH"] = ("rb_regex_match", "int rb_regex_match(const char *, const char *);"),
        ["REGEX_SEARCH"] = ("rb_regex_search", "int rb_regex_search(const char *, const char *);"),
        ["RANDOM_SEED"] = ("rb_random_seed", "int rb_random_seed(uint64_t);"),
        ["RANDOM_UINT32"] = ("rb_random_u32", "uint32_t rb_random_u32(void);"),
        ["RANDOM_RANGE"] = ("rb_random_range", "int32_t rb_random_range(int32_t, int32_t);"),
        ["RANDOM_REAL"] = ("rb_random_real", "double rb_random_real(void);")
    };

    private readonly IReadOnlyList<RatToken> _tokens;
    private readonly StringBuilder _directives = new();
    private readonly StringBuilder _output = new();
    private int _position;
    private int _indent;
    private bool _usesStdio;
    private bool _usesStdlib;
    private bool _usesString;
    private bool _usesMath;

    public RatforTranslator(string source) => _tokens = Lex(source);

    public string Translate()
    {
        while (Current.Kind != RatTokenKind.End)
        {
            SkipNewLines();
            if (Current.Kind == RatTokenKind.End) break;
            ParseStatement();
        }

        StringBuilder result = new();
        if (_usesStdio) result.AppendLine("#include <stdio.h>");
        if (_usesStdlib) result.AppendLine("#include <stdlib.h>");
        if (_usesString) result.AppendLine("#include <string.h>");
        if (_usesMath) result.AppendLine("#include <math.h>");
        RatToken[] builtinCalls = _tokens.Select((token, index) => (token, index))
            .Where(item => item.token.Kind == RatTokenKind.Identifier && Builtins.ContainsKey(item.token.Text) && item.index + 1 < _tokens.Count && _tokens[item.index + 1].Text == "(")
            .Select(item => item.token).ToArray();
        string[] usedBuiltins = builtinCalls.Select(token => Builtins[token.Text].CName).Distinct(StringComparer.Ordinal).ToArray();
        bool usesSize = builtinCalls.Any(token => Builtins[token.Text].Declaration.Contains("size_t", StringComparison.Ordinal));
        bool usesStdint = builtinCalls.Any(token => Builtins[token.Text].Declaration.Contains("int64_t", StringComparison.Ordinal)
            || Builtins[token.Text].Declaration.Contains("uint64_t", StringComparison.Ordinal)
            || Builtins[token.Text].Declaration.Contains("uint32_t", StringComparison.Ordinal));
        if (usesSize) result.AppendLine("#include <stddef.h>");
        if (usesStdint) result.AppendLine("#include <stdint.h>");
        foreach (string function in usedBuiltins)
            result.AppendLine("static " + Builtins.First(pair => pair.Value.CName == function).Value.Declaration);
        if (_directives.Length > 0)
        {
            result.Append(_directives);
            result.AppendLine();
        }
        else if (_usesStdio || usedBuiltins.Length > 0) result.AppendLine();
        result.AppendLine("int main(void)");
        result.AppendLine("{");
        result.Append(_output);
        result.AppendLine("}");
        return result.ToString();
    }

    private void ParseStatement()
    {
        SkipNewLines();
        if (Current.Kind == RatTokenKind.End) return;

        if (Is("{")) { ParseBlock(); return; }
        if (IsWord("define")) { ParseDefine(); return; }
        if (IsWord("if")) { ParseIf(); return; }
        if (IsWord("while")) { ParseWhile(); return; }
        if (IsWord("for")) { ParseFor(); return; }
        if (IsWord("do")) { ParseDoWhile(); return; }
        if (IsWord("switch")) { ParseSwitch(); return; }
        if (IsWord("case") || IsWord("default")) Fail("case/default is only valid inside switch.", Current);
        if (IsWord("break") || IsWord("next") || IsWord("continue") || IsWord("return"))
        {
            string keyword = Take().Text;
            string mapped = keyword.Equals("next", StringComparison.OrdinalIgnoreCase) ? "continue" : keyword;
            if (keyword.Equals("return", StringComparison.OrdinalIgnoreCase))
            {
                List<RatToken> value = [];
                while (Current.Kind is not (RatTokenKind.NewLine or RatTokenKind.End) && !Is(";") && !Is("}")) value.Add(Take());
                if (Is(";")) Advance();
                WriteLine(value.Count == 0 ? "return 0;" : $"return {Render(value)};");
                return;
            }
            if (Current.Text == ";") Advance();
            else if (Current.Kind is not (RatTokenKind.NewLine or RatTokenKind.End) && Current.Text != "}")
                Fail($"Unexpected token after '{keyword}'.", Current);
            WriteLine(mapped + ";");
            return;
        }
        ParseSimpleStatement();
    }

    private void ParseBlock()
    {
        Expect("{");
        WriteLine("{");
        _indent++;
        SkipNewLines();
        while (!Is("}") && Current.Kind != RatTokenKind.End)
        {
            if (IsWord("case") || IsWord("default")) break;
            ParseStatement();
            SkipNewLines();
        }
        if (!Is("}")) Fail("Expected '}' to close block.", Current);
        Expect("}");
        _indent--;
        WriteLine("}");
    }

    private void ParseIf()
    {
        Advance();
        string condition = ParseParenthesizedExpression("if");
        WriteLine($"if ({condition})");
        ParseControlledStatement();
        SkipNewLines();
        if (IsWord("else"))
        {
            Advance();
            WriteLine("else");
            ParseControlledStatement();
        }
    }

    private void ParseWhile()
    {
        Advance();
        string condition = ParseParenthesizedExpression("while");
        WriteLine($"while ({condition})");
        ParseControlledStatement();
    }

    private void ParseFor()
    {
        Advance();
        string header = ParseParenthesizedExpression("for");
        WriteLine($"for ({header})");
        ParseControlledStatement();
    }

    private void ParseDoWhile()
    {
        Advance();
        WriteLine("do");
        ParseControlledStatement();
        SkipNewLines();
        if (!IsWord("while")) Fail("Expected 'while' after do-body.", Current);
        Advance();
        string condition = ParseParenthesizedExpression("while");
        if (Is(";")) Advance();
        WriteLine($"while ({condition});");
    }

    private void ParseSwitch()
    {
        Advance();
        string expression = ParseParenthesizedExpression("switch");
        SkipNewLines();
        Expect("{");
        WriteLine($"switch ({expression})");
        WriteLine("{");
        _indent++;
        SkipNewLines();
        bool sawLabel = false;
        while (!Is("}") && Current.Kind != RatTokenKind.End)
        {
            if (IsWord("case"))
            {
                Advance();
                string caseValue = ReadUntilColon();
                WriteLine($"case {caseValue}:");
                sawLabel = true;
                continue;
            }
            if (IsWord("default"))
            {
                Advance();
                Expect(":");
                WriteLine("default:");
                sawLabel = true;
                continue;
            }
            if (!sawLabel) Fail("A switch body must begin with case or default.", Current);
            ParseStatement();
            SkipNewLines();
        }
        if (!Is("}")) Fail("Expected '}' to close switch.", Current);
        Expect("}");
        _indent--;
        WriteLine("}");
    }

    private string ReadUntilColon()
    {
        List<RatToken> value = [];
        int depth = 0;
        while (Current.Kind != RatTokenKind.End)
        {
            if (Current.Text == "(" || Current.Text == "[") depth++;
            if (Current.Text == ")" || Current.Text == "]") depth--;
            if (Current.Text == ":" && depth == 0) break;
            if (Current.Kind == RatTokenKind.NewLine) Fail("Expected ':' after case value.", Current);
            value.Add(Take());
        }
        if (value.Count == 0) Fail("Case label requires a value.", Current);
        Expect(":");
        return Render(value);
    }

    private void ParseControlledStatement()
    {
        SkipNewLines();
        if (Is("{")) { ParseBlock(); return; }
        _indent++;
        ParseStatement();
        _indent--;
    }

    private string ParseParenthesizedExpression(string owner)
    {
        SkipNewLines();
        Expect("(");
        List<RatToken> expression = [];
        int depth = 1;
        while (Current.Kind != RatTokenKind.End && depth > 0)
        {
            RatToken token = Take();
            if (token.Text == "(") depth++;
            if (token.Text == ")") depth--;
            if (depth > 0) expression.Add(token);
        }
        if (depth != 0) Fail($"Unclosed {owner} condition.", Current);
        if (expression.Count == 0) Fail($"{owner} condition cannot be empty.", Previous);
        return Render(expression);
    }

    private void ParseDefine()
    {
        RatToken define = Take();
        List<RatToken> line = [];
        while (Current.Kind is not (RatTokenKind.NewLine or RatTokenKind.End)) line.Add(Take());
        if (Current.Kind == RatTokenKind.NewLine) Advance();
        if (line.Count < 2 || line[0].Text != "(" && line[0].Kind != RatTokenKind.Identifier)
            Fail("define syntax is 'define NAME replacement' or 'define(NAME, replacement)'.", define);

        if (line[0].Text == "(")
        {
            if (line.Count < 5 || line[1].Kind != RatTokenKind.Identifier || line[2].Text != "," || line[^1].Text != ")")
                Fail("define(...) requires a name, comma, replacement, and closing parenthesis.", define);
            line = line.Skip(1).Take(line.Count - 2).ToList();
            int comma = line.FindIndex(static token => token.Text == ",");
            if (comma != 1) Fail("Function-like define macros are not supported.", define);
            line.RemoveAt(comma);
        }

        if (line.Any(static token => token.Text is "(" or ")"))
        {
            // Parentheses are valid in replacement expressions; only macro parameters are deliberately excluded.
        }
        string name = line[0].Text;
        if (!Regex.IsMatch(name, @"^[A-Za-z_][A-Za-z0-9_]*$")) Fail("Invalid macro name.", line[0]);
        string replacement = Render(line.Skip(1));
        if (string.IsNullOrWhiteSpace(replacement)) Fail("A define replacement cannot be empty.", define);
        _directives.AppendLine($"#define {name} {replacement}");
    }

    private void ParseSimpleStatement()
    {
        List<RatToken> statement = [];
        int parens = 0;
        int brackets = 0;
        int initializerBraces = 0;
        while (Current.Kind != RatTokenKind.End)
        {
            if (Current.Text == "(" ) parens++;
            if (Current.Text == ")") parens--;
            if (Current.Text == "[") brackets++;
            if (Current.Text == "]") brackets--;
            if (Current.Text == "{" && statement.Count > 0) initializerBraces++;
            if (Current.Text == "}" && initializerBraces > 0)
            {
                initializerBraces--;
                statement.Add(Take());
                continue;
            }
            if (Current.Text == ";" && parens == 0 && brackets == 0 && initializerBraces == 0) { Advance(); break; }
            if (Current.Kind == RatTokenKind.NewLine && parens == 0 && brackets == 0 && initializerBraces == 0) { Advance(); break; }
            if (Current.Text == "}" && parens == 0 && brackets == 0 && initializerBraces == 0) break;
            if (parens < 0 || brackets < 0) Fail("Unmatched closing delimiter.", Current);
            statement.Add(Take());
        }
        if (statement.Count == 0) Fail("Expected a statement.", Current);
        if (parens != 0 || brackets != 0) Fail("Unclosed expression delimiter.", statement[0]);
        _usesStdio |= statement.Any(static token => token.Text is "printf" or "puts" or "scanf" or "fprintf" or "fopen" or "fclose" or "fgets" or "fputs" or "fread" or "fwrite" or "fgetc" or "fputc" or "getchar" or "putchar" or "perror" or "FILE");
        _usesStdlib |= statement.Any(static token => token.Text is "malloc" or "calloc" or "realloc" or "free" or "exit" or "strtod" or "strtol" or "atoi" or "atof");
        _usesString |= statement.Any(static token => token.Text is "strcmp" or "strncmp" or "strcpy" or "strncpy" or "strcat" or "strlen" or "memcpy" or "memset");
        _usesMath |= statement.Any(static token => token.Text is "pow" or "sqrt" or "sin" or "cos" or "tan" or "fabs" or "floor" or "ceil");
        string rendered = Render(statement);
        if (rendered.StartsWith("#", StringComparison.Ordinal)) Fail("Only define directives are supported.", statement[0]);
        WriteLine(rendered + ";");
    }

    private static string Render(IEnumerable<RatToken> tokens)
    {
        RatToken[] source = tokens.ToArray();
        StringBuilder result = new();
        string? previous = null;
        for (int index = 0; index < source.Length; index++)
        {
            RatToken token = source[index];
            bool isBuiltinCall = token.Kind == RatTokenKind.Identifier && index + 1 < source.Length && source[index + 1].Text == "(" && Builtins.TryGetValue(token.Text, out _);
            string current = Operators.TryGetValue(token.Text, out string? replacement) ? replacement :
                isBuiltinCall ? Builtins[token.Text].CName : token.Text;
            bool separate = previous is not null &&
                ((IsIdentifierEnd(previous[^1]) && IsIdentifierStart(current[0])) ||
                 (char.IsDigit(previous[^1]) && (char.IsLetter(current[0]) || current[0] == '.')) ||
                 (previous[^1] == '.' && current[0] == '.') ||
                 (previous[^1] is '+' or '-' && current[0] == previous[^1]));
            if (separate) result.Append(' ');
            result.Append(current);
            previous = current;
        }
        return result.ToString();
    }

    private static bool IsIdentifierStart(char value) => char.IsLetter(value) || value == '_';
    private static bool IsIdentifierEnd(char value) => char.IsLetterOrDigit(value) || value == '_';

    private void WriteLine(string text) => _output.Append(' ', _indent * 4).AppendLine(text);
    private void SkipNewLines() { while (Current.Kind == RatTokenKind.NewLine) Advance(); }
    private bool Is(string text) => Current.Text == text;
    private bool IsWord(string word) => Current.Kind == RatTokenKind.Identifier && Current.Text.Equals(word, StringComparison.OrdinalIgnoreCase);
    private void Expect(string text) { if (!Is(text)) Fail($"Expected '{text}'.", Current); Advance(); }
    private void Advance() { if (_position < _tokens.Count - 1) _position++; }
    private RatToken Take() { RatToken token = Current; Advance(); return token; }
    private RatToken Current => _tokens[_position];
    private RatToken Previous => _tokens[Math.Max(0, _position - 1)];

    private static void Fail(string message, RatToken token) => throw new LanguageSyntaxException(new LanguageDiagnostic(message, token.Line, token.Column));

    private static IReadOnlyList<RatToken> Lex(string source)
    {
        List<RatToken> tokens = [];
        int i = 0, line = 1, column = 1;
        while (i < source.Length)
        {
            char ch = source[i];
            if (ch is ' ' or '\t' or '\r') { i++; column++; continue; }
            if (ch == '\n') { tokens.Add(new("\n", RatTokenKind.NewLine, line, column)); i++; line++; column = 1; continue; }
            if (ch == '/' && i + 1 < source.Length && source[i + 1] == '/')
            {
                while (i < source.Length && source[i] != '\n') { i++; column++; }
                continue;
            }
            if (ch == '#')
            {
                while (i < source.Length && source[i] != '\n') { i++; column++; }
                continue;
            }
            if (ch == '/' && i + 1 < source.Length && source[i + 1] == '*')
            {
                int startLine = line, startColumn = column;
                i += 2; column += 2;
                bool closed = false;
                while (i < source.Length)
                {
                    if (source[i] == '*' && i + 1 < source.Length && source[i + 1] == '/') { i += 2; column += 2; closed = true; break; }
                    if (source[i] == '\n') { i++; line++; column = 1; } else { i++; column++; }
                }
                if (!closed) throw new LanguageSyntaxException(new LanguageDiagnostic("Unterminated block comment.", startLine, startColumn));
                continue;
            }
            int tokenLine = line, tokenColumn = column, start = i;
            if (char.IsLetter(ch) || ch == '_')
            {
                i++; column++;
                while (i < source.Length && (char.IsLetterOrDigit(source[i]) || source[i] == '_')) { i++; column++; }
                if (i < source.Length && source[i] == '.' && start > 0 && source[start] == '.') { }
                tokens.Add(new(source[start..i], RatTokenKind.Identifier, tokenLine, tokenColumn));
                continue;
            }
            if (ch == '.')
            {
                i++; column++;
                while (i < source.Length && char.IsLetter(source[i])) { i++; column++; }
                if (i < source.Length && source[i] == '.') { i++; column++; tokens.Add(new(source[start..i], RatTokenKind.Operator, tokenLine, tokenColumn)); continue; }
                while (i < source.Length && char.IsDigit(source[i])) { i++; column++; }
                tokens.Add(new(source[start..i], RatTokenKind.Number, tokenLine, tokenColumn));
                continue;
            }
            if (char.IsDigit(ch))
            {
                i++; column++;
                while (i < source.Length && (char.IsLetterOrDigit(source[i]) || source[i] == '.')) { i++; column++; }
                if (i < source.Length && source[i] is '+' or '-' && i > start && source[i - 1] is 'e' or 'E') { i++; column++; }
                tokens.Add(new(source[start..i], RatTokenKind.Number, tokenLine, tokenColumn));
                continue;
            }
            if (ch is '\'' or '"')
            {
                char quote = ch; i++; column++; bool closed = false;
                while (i < source.Length)
                {
                    if (source[i] == '\\' && i + 1 < source.Length) { i += 2; column += 2; continue; }
                    if (source[i] == quote) { i++; column++; closed = true; break; }
                    if (source[i] == '\n') break;
                    i++; column++;
                }
                if (!closed) throw new LanguageSyntaxException(new LanguageDiagnostic("Unterminated string or character literal.", tokenLine, tokenColumn));
                tokens.Add(new(source[start..i], quote == '\'' ? RatTokenKind.Character : RatTokenKind.String, tokenLine, tokenColumn));
                continue;
            }
            string op = i + 1 < source.Length && source.Substring(i, 2) is "==" or "!=" or "<=" or ">=" or "&&" or "||" or "++" or "--" or "+=" or "-=" or "*=" or "/=" or "<<" or ">>"
                ? source.Substring(i, 2) : ch.ToString();
            i += op.Length; column += op.Length;
            tokens.Add(new(op, "{}()[];,:".Contains(op, StringComparison.Ordinal) ? RatTokenKind.Operator : RatTokenKind.Operator, tokenLine, tokenColumn));
        }
        tokens.Add(new("<end>", RatTokenKind.End, line, column));
        return tokens;
    }
}
