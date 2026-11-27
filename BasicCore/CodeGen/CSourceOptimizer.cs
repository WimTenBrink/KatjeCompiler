namespace KatjeCompiler.Core.CodeGen;

public static class CSourceOptimizer
{
    private sealed record Function(string Name, int Start, int End, string Body);

    private static readonly Regex FunctionPattern = new(
        @"(?m)^[ \t]*static[ \t]+(?:const[ \t]+)?[A-Za-z_]\w*(?:[ \t]*\*+)?[ \t]*([A-Za-z_]\w*)[ \t]*\([^(){};\r\n]*\)[ \t]*(?:\r?\n[ \t]*)?\{",
        RegexOptions.CultureInvariant);

    private static readonly Regex MainPattern = new(
        @"(?m)^[ \t]*int[ \t]+main[ \t]*\([^(){};\r\n]*\)[ \t]*(?:\r?\n[ \t]*)?\{",
        RegexOptions.CultureInvariant);

    public static string Minimize(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        string optimized = RemoveUnusedBasicInputMacros(source);
        string masked = MaskCText(optimized);
        var roots = new HashSet<string>(["main"], StringComparer.Ordinal);
        AddOverloadedJsonGetterRoots(masked, roots, FindFunctions(optimized, masked).Keys);
        optimized = RemoveUnreachableFunctions(optimized, roots);
        optimized = RemoveUnreferencedStaticObjects(optimized);
        return NormalizeIncludes(optimized, preserveSourceIncludes: false);
    }

    public static string PruneRuntime(string runtimeSource, string callerSource)
    {
        ArgumentNullException.ThrowIfNull(runtimeSource);
        ArgumentNullException.ThrowIfNull(callerSource);
        string runtimeCode = MaskCText(runtimeSource);
        var functions = FindFunctions(runtimeSource, runtimeCode);
        string maskedCaller = MaskCText(callerSource);
        HashSet<string> roots = FindFunctionReferences(maskedCaller, functions.Keys);
        AddOverloadedJsonGetterRoots(maskedCaller, roots, functions.Keys);
        string optimized = RemoveUnreachableFunctions(runtimeSource, roots);
        optimized = RemoveUnreferencedStaticObjects(optimized);
        return NormalizeIncludes(optimized, preserveSourceIncludes: false);
    }

    public static string GroupRuntimeSections(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        string masked = MaskCText(source);
        Function[] functions = FindFunctions(source, masked).Values.OrderBy(function => function.Start).ToArray();
        var declarations = new StringBuilder(source);
        foreach (Function function in functions.OrderByDescending(function => function.Start))
            declarations.Remove(function.Start, function.End - function.Start);

        string prelude = declarations.ToString();
        var extractedMacros = ExtractFeatureTestMacros(prelude);
        prelude = extractedMacros.RemainingSource;
        var extractedIncludes = ExtractUnconditionalIncludes(prelude);
        prelude = extractedIncludes.RemainingSource;
        string functionSource = string.Join(Environment.NewLine + Environment.NewLine,
            functions.Select(function => source[function.Start..function.End]));
        return string.Join(Environment.NewLine + Environment.NewLine,
            new[] { extractedMacros.Macros, extractedIncludes.Includes, prelude.Trim(), functionSource }
                .Where(section => !string.IsNullOrWhiteSpace(section)));
    }

    public static string DeduplicateIncludes(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return NormalizeIncludes(source, preserveSourceIncludes: true);
    }

    private static string RemoveUnreachableFunctions(string source, IEnumerable<string> rootNames)
    {
        string maskedSource = MaskCText(source);
        Dictionary<string, Function> functions = FindFunctions(source, maskedSource);
        if (functions.Count == 0) return source;

        var reachable = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>();
        foreach (string root in rootNames)
        {
            if (functions.ContainsKey(root)) pending.Push(root);
            else if (root == "main")
            {
                Match mainMatch = MainPattern.Match(source);
                if (mainMatch.Success)
                {
                    int openingBrace = mainMatch.Index + mainMatch.Length - 1;
                    int closingBrace = FindMatchingBrace(maskedSource, openingBrace);
                    if (closingBrace >= 0)
                        foreach (string reference in FindFunctionReferences(maskedSource[(openingBrace + 1)..closingBrace], functions.Keys))
                            if (functions.ContainsKey(reference)) pending.Push(reference);
                }
            }
        }
        while (pending.TryPop(out string? current))
        {
            if (!reachable.Add(current)) continue;
            foreach (string reference in FindFunctionReferences(functions[current].Body, functions.Keys))
                if (functions.ContainsKey(reference) && !reachable.Contains(reference)) pending.Push(reference);
        }

        var removals = functions.Values.Where(function => !reachable.Contains(function.Name))
            .OrderByDescending(function => function.Start).ToArray();
        var result = new StringBuilder(source);
        foreach (Function function in removals) result.Remove(function.Start, function.End - function.Start);
        return result.ToString();
    }

    private static Dictionary<string, Function> FindFunctions(string source, string maskedSource)
    {
        var functions = new Dictionary<string, Function>(StringComparer.Ordinal);
        foreach (Match match in FunctionPattern.Matches(source))
        {
            int openingBrace = match.Index + match.Length - 1;
            int closingBrace = FindMatchingBrace(maskedSource, openingBrace);
            if (closingBrace < 0) continue;
            string name = match.Groups[1].Value;
            functions[name] = new Function(name, match.Index, closingBrace + 1, maskedSource[(openingBrace + 1)..closingBrace]);
        }
        return functions;
    }

    private static int FindMatchingBrace(string source, int openingBrace)
    {
        int depth = 0;
        for (int index = openingBrace; index < source.Length; index++)
        {
            if (source[index] == '{') depth++;
            else if (source[index] == '}' && --depth == 0) return index;
        }
        return -1;
    }

    private static HashSet<string> FindFunctionReferences(string source, IEnumerable<string> functionNames)
    {
        var references = new HashSet<string>(StringComparer.Ordinal);
        foreach (string name in functionNames)
            if (Regex.IsMatch(source, $@"\b{Regex.Escape(name)}\b", RegexOptions.CultureInvariant)) references.Add(name);
        return references;
    }

    private static void AddOverloadedJsonGetterRoots(string maskedCaller, HashSet<string> roots, IEnumerable<string> functionNames)
    {
        HashSet<string> functions = functionNames.ToHashSet(StringComparer.Ordinal);
        AddRoot("rb_json_get_string", "rb_json_get_string_path", 2, 4);
        AddRoot("rb_json_get_number", "rb_json_get_number_path", 2, 3);

        void AddRoot(string legacyName, string pathName, int pathArity, int legacyArity)
        {
            if (!functions.Contains(pathName)) return;
            if (HasCallArity(maskedCaller, legacyName, pathArity)) roots.Add(pathName);
            if (!HasCallArity(maskedCaller, legacyName, legacyArity)) roots.Remove(legacyName);
        }
    }

    private static bool HasCallArity(string source, string functionName, int arity)
    {
        foreach (Match match in Regex.Matches(source, $@"\b{Regex.Escape(functionName)}\s*\(", RegexOptions.CultureInvariant))
        {
            int opening = source.IndexOf('(', match.Index + match.Length - 1);
            int parentheses = 0, brackets = 0, braces = 0, commas = 0;
            bool hasArgument = false;
            for (int index = opening + 1; index < source.Length; index++)
            {
                char current = source[index];
                if (current == ')' && parentheses == 0 && brackets == 0 && braces == 0)
                {
                    if ((hasArgument ? commas + 1 : 0) == arity) return true;
                    break;
                }
                switch (current)
                {
                    case '(': parentheses++; break;
                    case ')': parentheses--; break;
                    case '[': brackets++; break;
                    case ']': brackets--; break;
                    case '{': braces++; break;
                    case '}': braces--; break;
                    case ',' when parentheses == 0 && brackets == 0 && braces == 0: commas++; break;
                }
                if (!char.IsWhiteSpace(current)) hasArgument = true;
            }
        }
        return false;
    }

    private static string RemoveUnreferencedStaticObjects(string source)
    {
        string result = source;
        while (true)
        {
            string masked = MaskCText(result);
            Dictionary<string, Function> functions = FindFunctions(result, masked);
            char[] topLevel = masked.ToCharArray();
            foreach (Function function in functions.Values)
                for (int index = function.Start; index < function.End; index++)
                    if (topLevel[index] is not ('\r' or '\n')) topLevel[index] = ' ';

            string globalDeclarations = new(topLevel);
            var removals = new List<(int Start, int End)>();
            foreach (Match match in Regex.Matches(globalDeclarations, @"(?m)^[ \t]*static\b"))
            {
                int semicolon = globalDeclarations.IndexOf(';', match.Index);
                if (semicolon < 0) continue;
                string maskedDeclaration = globalDeclarations[match.Index..(semicolon + 1)];
                string[] names = GetDeclaredNames(maskedDeclaration);
                if (names.Length == 0) continue;
                char[] outside = masked.ToCharArray();
                Array.Fill(outside, ' ', match.Index, semicolon + 1 - match.Index);
                bool referenced = names.Any(name => Regex.IsMatch(new string(outside), $@"\b{Regex.Escape(name)}\b", RegexOptions.CultureInvariant));
                if (!referenced) removals.Add((match.Index, semicolon + 1));
            }
            if (removals.Count == 0) return result;
            var builder = new StringBuilder(result);
            foreach ((int start, int end) in removals.OrderByDescending(range => range.Start)) builder.Remove(start, end - start);
            string next = builder.ToString();
            if (next.Length == result.Length) return result;
            result = next;
        }
    }

    private static string[] GetDeclaredNames(string declaration)
    {
        string body = Regex.Replace(declaration, @"^\s*static\s+", string.Empty, RegexOptions.CultureInvariant);
        var declarators = new List<string>();
        int start = 0, parentheses = 0, brackets = 0, braces = 0;
        for (int index = 0; index < body.Length; index++)
        {
            switch (body[index])
            {
                case '(': parentheses++; break;
                case ')': parentheses--; break;
                case '[': brackets++; break;
                case ']': brackets--; break;
                case '{': braces++; break;
                case '}': braces--; break;
                case ',' when parentheses == 0 && brackets == 0 && braces == 0:
                    declarators.Add(body[start..index]);
                    start = index + 1;
                    break;
                case ';' when parentheses == 0 && brackets == 0 && braces == 0:
                    declarators.Add(body[start..index]);
                    break;
            }
        }

        return declarators.Select(declarator =>
            {
                int initializer = declarator.IndexOf('=');
                string definition = initializer < 0 ? declarator : declarator[..initializer];
                Match pointer = Regex.Match(definition, @"\(\s*\*+\s*([A-Za-z_]\w*)\s*\)", RegexOptions.CultureInvariant);
                if (pointer.Success) return pointer.Groups[1].Value;
                Match array = Regex.Match(definition, @"([A-Za-z_]\w*)\s*(?:\[[^\]]*\])*\s*$", RegexOptions.CultureInvariant);
                return array.Success ? array.Groups[1].Value : string.Empty;
            })
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    private static string NormalizeIncludes(string source, bool preserveSourceIncludes)
    {
        const string sdlMainHandledPattern = "(?m)^[ \\t]*#define[ \\t]+SDL_MAIN_HANDLED[ \\t]*(?:\\r?\\n)?";
        bool handlesSdlMain = Regex.IsMatch(source, sdlMainHandledPattern, RegexOptions.CultureInvariant);
        source = Regex.Replace(source, sdlMainHandledPattern, string.Empty, RegexOptions.CultureInvariant);
        var extractedMacros = ExtractFeatureTestMacros(source);
        var extractedIncludes = ExtractUnconditionalIncludes(extractedMacros.RemainingSource);
        string code = MaskCText(extractedIncludes.RemainingSource);
        string[] includes = extractedIncludes.Includes.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
            .Where(include => preserveSourceIncludes || IsHeaderUsed(include, code))
            .ToArray();
        var prefixes = new List<string>();
        if (handlesSdlMain) prefixes.Add("#define SDL_MAIN_HANDLED");
        if (!string.IsNullOrWhiteSpace(extractedMacros.Macros)) prefixes.Add(extractedMacros.Macros);
        if (includes.Length > 0) prefixes.Add(string.Join(Environment.NewLine, includes));
        string prefix = string.Join(Environment.NewLine, prefixes);
        if (prefix.Length == 0) return extractedIncludes.RemainingSource.TrimStart('\r', '\n');
        return prefix + Environment.NewLine + extractedIncludes.RemainingSource.TrimStart('\r', '\n');
    }

    private static (string Macros, string RemainingSource) ExtractFeatureTestMacros(string source)
    {
        const string pattern = "(?m)^[ \\t]*#ifndef _WIN32\\r?\\n[ \\t]*#define (?:_POSIX_C_SOURCE 200809L|_GNU_SOURCE)\\r?\\n[ \\t]*#endif[ \\t]*(?:\\r?\\n)?";
        MatchCollection matches = Regex.Matches(source, pattern, RegexOptions.CultureInvariant);
        if (matches.Count == 0) return (string.Empty, source);
        string macros = string.Join(Environment.NewLine, matches.Select(match => match.Value.Trim()).Distinct(StringComparer.Ordinal));
        var remaining = new StringBuilder(source);
        foreach (Match match in matches.Cast<Match>().Reverse()) remaining.Remove(match.Index, match.Length);
        return (macros, remaining.ToString());
    }

    private static (string Includes, string RemainingSource) ExtractUnconditionalIncludes(string source)
    {
        var includes = new List<string>();
        var remaining = new StringBuilder();
        int conditionalDepth = 0;
        foreach (string line in source.Split(["\r\n", "\n"], StringSplitOptions.None))
        {
            string directive = line.TrimStart();
            if (conditionalDepth == 0 && Regex.IsMatch(line,
                "^[ \\t]*#include[ \\t]+(?:<[^>\\r\\n]+>|\"[^\"\\r\\n]+\")[ \\t]*$", RegexOptions.CultureInvariant))
                includes.Add(line.Trim());
            else
                remaining.AppendLine(line);

            if (directive.StartsWith("#if", StringComparison.Ordinal)) conditionalDepth++;
            else if (directive.StartsWith("#endif", StringComparison.Ordinal)) conditionalDepth = Math.Max(0, conditionalDepth - 1);
        }
        return (string.Join(Environment.NewLine, includes.Distinct(StringComparer.OrdinalIgnoreCase)), remaining.ToString());
    }

    private static bool IsHeaderUsed(string include, string code)
    {
        string header = Regex.Match(include, "[<\"]([^>\"]+)[>\"]").Groups[1].Value;
        string? symbolPattern = header.ToLowerInvariant() switch
        {
            "stdio.h" => @"\b(FILE|stdin|stdout|stderr|EOF|printf|fprintf|sprintf|snprintf|scanf|scanf_s|fscanf|fscanf_s|puts|fputs|putchar|getchar|fgetc|ungetc|fgets|fputc|fopen|fopen_s|fclose|fflush|feof|ferror|fread|fwrite|remove|rename|perror)\b",
            "stdlib.h" => @"\b(malloc|calloc|realloc|free|exit|abort|EXIT_SUCCESS|EXIT_FAILURE|strtod|strtol|strtoul|atoi|atof|rand|srand|RAND_MAX|qsort|bsearch|abs|labs|llabs|getenv)\b",
            "string.h" => @"\b(strlen|strcmp|strncmp|strcpy|strncpy|strcat|strncat|strstr|strchr|strcspn|strpbrk|memcpy|memmove|memset|memcmp|strerror|strncmp)\b",
            "ctype.h" => @"\b(isalnum|isalpha|isdigit|isspace|islower|isupper|tolower|toupper)\b",
            "math.h" => @"\b(acos|asin|atan|atan2|ceil|cos|cosh|exp|fabs|floor|fmax|fmin|fmod|hypot|log|log10|log2|pow|round|sin|sinh|sqrt|tan|tanh|trunc|isfinite|NAN)\b",
            "time.h" => @"\b(clock|time|difftime|CLOCKS_PER_SEC|time_t|clock_t|strftime|gmtime_s|gmtime_r|localtime_s|localtime_r|tm|timespec|nanosleep|clock_gettime|CLOCK_MONOTONIC)\b",
            "stdint.h" => @"\b(int8_t|int16_t|int32_t|int64_t|uint8_t|uint16_t|uint32_t|uint64_t|intptr_t|uintptr_t|SIZE_MAX|UINT64_MAX|UINT32_MAX)\b",
            "stddef.h" => @"\b(NULL|size_t|ptrdiff_t|wchar_t|max_align_t)\b",
            "errno.h" => @"\b(errno|ERANGE|EINTR)\b",
            "stdbool.h" => @"\b(bool|true|false)\b",
            "limits.h" => @"\b(CHAR_BIT|INT_MAX|INT_MIN|LONG_MAX|LONG_MIN|UINT_MAX|ULONG_MAX)\b",
            "SDL2/SDL.h" => @"\bSDL_[A-Za-z_]\w*\b",
            "windows.h" => @"\b(DWORD|LARGE_INTEGER|Sleep|QueryPerformanceFrequency|QueryPerformanceCounter)\b",
            "sqlite3.c" => @"\bsqlite3_[A-Za-z_]\w*\b",
            _ => null
        };
        return symbolPattern is null || Regex.IsMatch(code, symbolPattern, RegexOptions.CultureInvariant);
    }

    private static string RemoveUnusedBasicInputMacros(string source)
    {
        Match block = Regex.Match(source,
            @"(?m)^[ \t]*#ifdef _MSC_VER\r?\n[ \t]*#define __basic_scanf scanf_s\r?\n[ \t]*#define __basic_fscanf fscanf_s\r?\n[ \t]*#else\r?\n[ \t]*#define __basic_scanf scanf\r?\n[ \t]*#define __basic_fscanf fscanf\r?\n[ \t]*#endif[ \t]*(?:\r?\n)?",
            RegexOptions.CultureInvariant);
        if (!block.Success) return source;
        string outside = source.Remove(block.Index, block.Length);
        string masked = MaskCText(outside);
        if (Regex.IsMatch(masked, @"\b__(?:basic_scanf|basic_fscanf)\b", RegexOptions.CultureInvariant)) return source;
        return outside;
    }

    private static string MaskCText(string source)
    {
        char[] result = source.ToCharArray();
        int state = 0;
        bool escaped = false;
        for (int index = 0; index < result.Length; index++)
        {
            char current = source[index];
            char next = index + 1 < source.Length ? source[index + 1] : '\0';
            if (state == 0)
            {
                if (current == '"') { state = 1; result[index] = ' '; }
                else if (current == '\'') { state = 2; result[index] = ' '; }
                else if (current == '/' && next == '/') { state = 3; result[index] = result[index + 1] = ' '; index++; }
                else if (current == '/' && next == '*') { state = 4; result[index] = result[index + 1] = ' '; index++; }
            }
            else if (state is 1 or 2)
            {
                result[index] = current is '\r' or '\n' ? current : ' ';
                if (escaped) escaped = false;
                else if (current == '\\') escaped = true;
                else if ((state == 1 && current == '"') || (state == 2 && current == '\'')) state = 0;
            }
            else if (state == 3)
            {
                if (current is '\r' or '\n') state = 0;
                else result[index] = ' ';
            }
            else
            {
                result[index] = current is '\r' or '\n' ? current : ' ';
                if (current == '*' && next == '/') { result[index + 1] = ' '; index++; state = 0; }
            }
        }
        return new string(result);
    }
}
