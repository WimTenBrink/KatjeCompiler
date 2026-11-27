namespace KatjeCompiler.Services;

public static class CodeFormattingService
{
    private static readonly string[] CKeywords = [
        "auto", "break", "case", "char", "const", "continue", "default", "do", "double", "else", "enum", "extern", "float", "for", "goto", "if", "int", "long", "register", "return", "short", "signed", "sizeof", "static", "struct", "switch", "typedef", "union", "unsigned", "void", "volatile", "while", "#include", "#define", "NULL", "size_t", "printf", "scanf", "puts", "malloc", "free"
    ];

    private static readonly string[] PascalKeywords = [
        "and", "array", "begin", "case", "char", "const", "div", "do", "downto", "else", "end", "file", "for", "function", "goto", "if", "in", "integer", "label", "mod", "not", "of", "or", "packed", "procedure", "program", "read", "readln", "real", "record", "repeat", "set", "then", "to", "type", "until", "var", "while", "with", "write", "writeln", "boolean", "true", "false"
    ];

    private static readonly string[] BasicKeywords = [
        "LET", "DIM", "PRINT", "IF", "THEN", "ELSE", "GOTO", "GOSUB", "RETURN", "FOR", "TO", "STEP", "NEXT", "WHILE", "WEND", "DATA", "READ", "RESTORE", "PAUSE", "END", "STOP", "CLS", "INK", "PAPER", "COLOR", "LOCATE", "SCREEN", "INPUT", "OPEN", "CLOSE", "REM", "ABS", "INT", "SGN", "SQR", "SIN", "COS", "TAN", "LOG", "EXP", "RND", "LEN", "LEFT$", "RIGHT$", "MID$", "CHR$", "ASC", "STR$", "VAL"
    ];

    public static IReadOnlyList<string> CompletionWords(string extension) => extension.ToLowerInvariant() switch
    {
        ".c" => CKeywords,
        ".pas" => PascalKeywords,
        ".bas" => BasicKeywords,
        _ => []
    };

    public static string Format(string source, string extension) => extension.ToLowerInvariant() switch
    {
        ".c" => FormatC(source),
        ".pas" => FormatPascal(source),
        ".bas" => FormatBasic(source),
        _ => source
    };

    public static string AddSourceFileComment(string source, string sourcePath)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        string safePath = sourcePath.Replace("*/", "* /", StringComparison.Ordinal)
            .Replace('\r', ' ').Replace('\n', ' ');
        return $"/* Generated from source file: {safePath} */{Environment.NewLine}{source}";
    }

    public static string RenumberBasic(string source)
    {
        string[] lines = source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        int lineNumber = 10;
        for (int index = 0; index < lines.Length; index++)
        {
            string trimmed = lines[index].TrimStart();
            if (trimmed.Length == 0) continue;
            if (lineNumber > 65535) throw new InvalidOperationException("BASIC supports line numbers through 65535; remove blank/comment-only lines or split the program before renumbering.");
            System.Text.RegularExpressions.Match prefix = System.Text.RegularExpressions.Regex.Match(trimmed, @"^\d+\s*");
            string statement = prefix.Success ? trimmed[prefix.Length..] : trimmed;
            lines[index] = $"{lineNumber} {statement}";
            lineNumber = checked(lineNumber + 10);
        }
        return string.Join(Environment.NewLine, lines);
    }

    private static string FormatBasic(string source) => string.Join(Environment.NewLine,
        source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n')
            .Select(line => line.TrimEnd()));

    private static string FormatC(string source)
    {
        string[] lines = source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var output = new StringBuilder(source.Length + 128);
        var line = new StringBuilder();
        int indentation = 0;
        int parentheses = 0;
        bool inBlockComment = false;

        foreach (string original in lines)
        {
            string trimmed = original.Trim();
            if (trimmed.Length == 0)
            {
                FlushLine();
                if (output.Length > 0 && output[^1] != '\n') output.AppendLine();
                continue;
            }
            if (!inBlockComment && trimmed.StartsWith('#'))
            {
                FlushLine();
                output.AppendLine(trimmed);
                continue;
            }

            bool inString = false;
            bool inCharacter = false;
            bool escaped = false;
            for (int index = 0; index < original.Length; index++)
            {
                char current = original[index];
                char next = index + 1 < original.Length ? original[index + 1] : '\0';
                if (inBlockComment)
                {
                    line.Append(current);
                    if (current == '*' && next == '/')
                    {
                        line.Append(next);
                        inBlockComment = false;
                        index++;
                    }
                    continue;
                }
                if (inString || inCharacter)
                {
                    line.Append(current);
                    if (escaped) escaped = false;
                    else if (current == '\\') escaped = true;
                    else if (inString && current == '"') inString = false;
                    else if (inCharacter && current == '\'') inCharacter = false;
                    continue;
                }
                if (current == '/' && next == '/')
                {
                    line.Append(original.AsSpan(index));
                    break;
                }
                if (current == '/' && next == '*')
                {
                    line.Append("/*");
                    inBlockComment = true;
                    index++;
                    continue;
                }
                if (current == '"') { inString = true; line.Append(current); continue; }
                if (current == '\'') { inCharacter = true; line.Append(current); continue; }
                if (current == '(') parentheses++;
                else if (current == ')') parentheses = Math.Max(0, parentheses - 1);
                if (current == '{')
                {
                    AppendSpaceIfNeeded();
                    line.Append(current);
                    FlushLine();
                    indentation++;
                    continue;
                }
                if (current == '}')
                {
                    FlushLine();
                    indentation = Math.Max(0, indentation - 1);
                    line.Append(current);
                    if (char.IsAsciiLetter(next) || next == '_') line.Append(' ');
                    continue;
                }
                if (current == ';')
                {
                    line.Append(current);
                    if (parentheses == 0) FlushLine();
                    continue;
                }
                if (char.IsWhiteSpace(current))
                {
                    AppendSpaceIfNeeded();
                    continue;
                }
                line.Append(current);
            }
            FlushLine();
        }

        return output.ToString().TrimEnd();

        void AppendSpaceIfNeeded()
        {
            if (line.Length > 0 && !char.IsWhiteSpace(line[^1])) line.Append(' ');
        }

        void FlushLine()
        {
            string text = line.ToString().Trim();
            line.Clear();
            if (text.Length == 0) return;
            output.Append(' ', indentation * 4).AppendLine(text);
        }
    }

    private static string FormatPascal(string source)
    {
        string[] lines = source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var output = new List<string>(lines.Length);
        int blockDepth = 0;
        bool declarationSection = false;
        bool inParenthesizedComment = false;
        bool inBraceComment = false;
        foreach (string original in lines)
        {
            string line = original.Trim();
            if (line.Length == 0) { output.Add(string.Empty); continue; }
            List<string> tokens = GetPascalWords(line, ref inParenthesizedComment, ref inBraceComment);
            if (tokens.Count == 0) { output.Add(new string(' ', blockDepth * 4) + line); continue; }
            string first = tokens[0];
            if (first is "begin" or "end" or "until") declarationSection = false;
            bool startsDeclarationSection = first is "var" or "const" or "type";
            if (startsDeclarationSection) declarationSection = true;
            int leadingClosers = tokens.TakeWhile(token => token is "end" or "until").Count();
            int lineIndentation = Math.Max(0, blockDepth - leadingClosers);
            if (declarationSection && !startsDeclarationSection && first is not "begin" and not "procedure" and not "function")
                lineIndentation++;
            output.Add(new string(' ', lineIndentation * 4) + line);
            int openings = tokens.Count(token => token is "begin" or "record" or "repeat" or "case");
            int closings = tokens.Count(token => token is "end" or "until");
            blockDepth = Math.Max(0, blockDepth + openings - closings);
        }
        return string.Join(Environment.NewLine, output).TrimEnd();
    }

    private static List<string> GetPascalWords(string line, ref bool inParenthesizedComment, ref bool inBraceComment)
    {
        var words = new List<string>();
        for (int index = 0; index < line.Length; index++)
        {
            char current = line[index];
            char next = index + 1 < line.Length ? line[index + 1] : '\0';
            if (inParenthesizedComment)
            {
                if (current == '*' && next == ')') { inParenthesizedComment = false; index++; }
                continue;
            }
            if (inBraceComment)
            {
                if (current == '}') inBraceComment = false;
                continue;
            }
            if (current == '{')
            {
                int close = line.IndexOf('}', index + 1);
                if (close < 0) { inBraceComment = true; break; }
                index = close;
                continue;
            }
            if (current == '(' && next == '*') { inParenthesizedComment = true; index++; continue; }
            if (current == '/' && next == '/') break;
            if (current == '\'')
            {
                index++;
                while (index < line.Length)
                {
                    if (line[index++] != '\'') continue;
                    if (index < line.Length && line[index] == '\'') { index++; continue; }
                    break;
                }
                continue;
            }
            if (!char.IsAsciiLetter(current) && current != '_') continue;
            int start = index++;
            while (index < line.Length && (char.IsAsciiLetterOrDigit(line[index]) || line[index] == '_')) index++;
            words.Add(line[start..index].ToLowerInvariant());
            index--;
        }
        return words;
    }

    }
