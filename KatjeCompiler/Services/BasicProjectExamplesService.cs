namespace KatjeCompiler.Services;

public sealed record LanguageCodeExample(
    string LanguageId,
    string LanguageName,
    string Extension,
    string Name,
    string Description,
    IReadOnlyList<string> RuntimeCoreIds,
    string Source)
{
    public string? RuntimeCoreId { get; init; }
    public override string ToString() => Name;
}

public sealed class BasicProjectExamplesService(string settingsDirectory, string dataDirectory)
{
    private const int BuiltInCatalogVersion = 3;
    private readonly string _examplesPath = Path.Combine(settingsDirectory, "language-examples.json");
    private readonly string _catalogVersionPath = Path.Combine(settingsDirectory, "language-examples-version.json");
    private readonly string _languageDataPath = Path.Combine(dataDirectory, "data");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public void EnsureLanguageFolders()
    {
        Directory.CreateDirectory(_languageDataPath);
        foreach (ILanguageCore language in CompilerCore.Languages)
            Directory.CreateDirectory(Path.Combine(_languageDataPath, BasicProjectWorkspaceService.GetLanguageFolderName(language)));
    }

    public async Task<IReadOnlyList<LanguageCodeExample>> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (File.Exists(_examplesPath))
        {
            string json = await File.ReadAllTextAsync(_examplesPath, cancellationToken).ConfigureAwait(false);
            LanguageCodeExample[] examples = JsonSerializer.Deserialize<LanguageCodeExample[]>(json)
                ?? throw new JsonException($"Language examples are empty or invalid: {_examplesPath}");
            examples = MigrateLegacyLanguageIds(examples);
            Validate(examples);
            int catalogVersion = await LoadCatalogVersionAsync(cancellationToken).ConfigureAwait(false);
            if (catalogVersion >= BuiltInCatalogVersion)
                return await IncludeDataAndRuntimeExamplesAsync(examples, cancellationToken).ConfigureAwait(false);

            LanguageCodeExample[] builtInExamples = CreateDefaults();
            Validate(builtInExamples);
            var merged = examples.ToList();
            HashSet<string> existingIds = examples
                .Select(example => $"{example.LanguageId}:{example.Name}")
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (LanguageCodeExample example in builtInExamples)
                if (existingIds.Add($"{example.LanguageId}:{example.Name}")) merged.Add(example);
            if (merged.Count != examples.Length)
            {
                await File.WriteAllTextAsync(_examplesPath, JsonSerializer.Serialize(merged, JsonOptions), cancellationToken).ConfigureAwait(false);
                Log.Information("Added {ExampleCount} built-in language examples to {ExamplesPath}", merged.Count - examples.Length, _examplesPath);
            }
            await SaveCatalogVersionAsync(cancellationToken).ConfigureAwait(false);
            return await IncludeDataAndRuntimeExamplesAsync(merged, cancellationToken).ConfigureAwait(false);
        }

        LanguageCodeExample[] defaults = CreateDefaults();
        Validate(defaults);
        Directory.CreateDirectory(Path.GetDirectoryName(_examplesPath)!);
        await File.WriteAllTextAsync(_examplesPath, JsonSerializer.Serialize(defaults, JsonOptions), cancellationToken).ConfigureAwait(false);
        await SaveCatalogVersionAsync(cancellationToken).ConfigureAwait(false);
        Log.Information("Created default language example catalog at {ExamplesPath} with {ExampleCount} examples", _examplesPath, defaults.Length);
        return await IncludeDataAndRuntimeExamplesAsync(defaults, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<LanguageCodeExample>> IncludeDataAndRuntimeExamplesAsync(
        IReadOnlyList<LanguageCodeExample> examples, CancellationToken cancellationToken)
    {
        List<LanguageCodeExample> allExamples = examples.ToList();
        allExamples.AddRange(await LoadLanguageDataExamplesAsync(cancellationToken).ConfigureAwait(false));
        return IncludeRuntimeExamples(allExamples);
    }

    private async Task<IReadOnlyList<LanguageCodeExample>> LoadLanguageDataExamplesAsync(CancellationToken cancellationToken)
    {
        EnsureLanguageFolders();
        ILanguageCore[] languages = CompilerCore.Languages.ToArray();
        var directories = new Dictionary<ILanguageCore, string>();
        foreach (ILanguageCore language in languages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string directory = Path.Combine(_languageDataPath, BasicProjectWorkspaceService.GetLanguageFolderName(language));
            Directory.CreateDirectory(directory);
            directories.Add(language, directory);
        }

        var examples = new List<LanguageCodeExample>();
        foreach ((ILanguageCore language, string directory) in directories)
        {
            foreach (string sourcePath in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                cancellationToken.ThrowIfCancellationRequested();
                string extension = Path.GetExtension(sourcePath);
                if (!language.SourceExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase)) continue;
                string source = await File.ReadAllTextAsync(sourcePath, cancellationToken).ConfigureAwait(false);
                if (IsGeneratedCSource(sourcePath, source)) continue;

                string relativePath = Path.GetRelativePath(directory, sourcePath);
                examples.Add(new LanguageCodeExample(language.Id, language.Name, extension,
                    $"Data: {relativePath}", $"Source file found in the {language.Name} data folder ({relativePath}).", [], source));
            }
        }
        return examples;
    }

    private static bool IsGeneratedCSource(string sourcePath, string source)
    {
        if (!Path.GetExtension(sourcePath).Equals(".c", StringComparison.OrdinalIgnoreCase)) return false;
        if (sourcePath.EndsWith(".generated.c", StringComparison.OrdinalIgnoreCase)) return true;
        return source.TrimStart('\uFEFF', ' ', '\t', '\r', '\n')
            .StartsWith("/* Generated from source file:", StringComparison.Ordinal);
    }

    private static LanguageCodeExample[] MigrateLegacyLanguageIds(IEnumerable<LanguageCodeExample> examples) => examples
        .Select(example => example.LanguageId.Equals("awk", StringComparison.OrdinalIgnoreCase)
            ? example with { LanguageId = "awk-bounded", LanguageName = CompilerCore.GetLanguage(example.Extension).Name }
            : example)
        .ToArray();

    private static IReadOnlyList<LanguageCodeExample> IncludeRuntimeExamples(IReadOnlyList<LanguageCodeExample> examples)
    {
        List<LanguageCodeExample> allExamples = examples.ToList();
        foreach (IRuntimeCore runtime in ProjectRuntimeCoreCatalog.CreateCores())
            foreach (string languageId in runtime.LanguageBindings.Keys)
            {
                ILanguageCore language = CompilerCore.Languages.Single(core => core.Id.Equals(languageId, StringComparison.OrdinalIgnoreCase));
                string extension = language.SourceExtensions.First();
                string source = runtime.GetExample(languageId);
                string translated;
                try
                {
                    translated = CompilerCore.TranslateToC(extension, source);
                }
                catch (Exception exception) when (exception is LanguageCore.LanguageSyntaxException ||
                    exception.GetType().Name.EndsWith("SyntaxException", StringComparison.Ordinal))
                {
                    Log.Warning(exception, "Skipping invalid {RuntimeCore} example for language {LanguageId}", runtime.Definition.Id, languageId);
                    continue;
                }
                if (!runtime.Definition.RequiresSqliteAmalgamation)
                {
                    var configuration = new KatjeCompilerProjectConfiguration();
                    RuntimeCoreBuildPlan plan = CompilerCore.CreateRuntimeBuildPlan(configuration, extension);
                    try
                    {
                        _ = CompilerCore.ComposeCSource(translated, plan, configuration);
                    }
                    catch (InvalidOperationException exception) when (exception.Message.StartsWith(
                        "Generated C requires runtime library ", StringComparison.Ordinal))
                    {
                        Log.Warning(exception, "Skipping {RuntimeCore} example for language {LanguageId} because its generated C requires an unavailable runtime binding",
                            runtime.Definition.Id, languageId);
                        continue;
                    }
                }
                string requirements = runtime.Definition.RequiresSqliteAmalgamation
                    ? " Configure the SQLite amalgamation path before building."
                    : runtime.Definition.RequiresGraphics || runtime.Definition.RequiresSdl2 ? " Requires SDL2 development files to build." : string.Empty;
                IReadOnlyDictionary<string, string> featureDescriptions = RuntimeCoreManualBuilder.GetFeatureDescriptions(runtime, languageId);
                string[] demonstratedFeatures = runtime.LanguageBindings[languageId]().Members
                    .Where(member => Regex.IsMatch(source, $@"(?<![\p{{L}}\p{{N}}_]){Regex.Escape(member.Name)}(?![\p{{L}}\p{{N}}_])",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    .Select(member => featureDescriptions[member.Name])
                    .Where(description => !string.IsNullOrWhiteSpace(description))
                    .Select(description => description.Trim().TrimEnd('.'))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Take(3)
                    .ToArray();
                string description = demonstratedFeatures.Length > 0
                    ? $"Try this {runtime.Definition.Name} example in {language.Name}: {string.Join("; ", demonstratedFeatures)}.{requirements}"
                    : $"Try this {runtime.Definition.Name} example in {language.Name}: {runtime.Definition.Description.TrimEnd('.')}.{requirements}";
                allExamples.Add(new LanguageCodeExample(language.Id, language.Name, extension,
                    $"{runtime.Definition.Name} example", description, [runtime.Definition.Id], source)
                    { RuntimeCoreId = runtime.Definition.Id });
            }
        return allExamples;
    }

    private async Task<int> LoadCatalogVersionAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_catalogVersionPath)) return 0;
        string json = await File.ReadAllTextAsync(_catalogVersionPath, cancellationToken).ConfigureAwait(false);
        int version = JsonSerializer.Deserialize<int>(json);
        if (version < 0) throw new JsonException($"Language example catalog version is invalid: {_catalogVersionPath}");
        return version;
    }

    private Task SaveCatalogVersionAsync(CancellationToken cancellationToken) =>
        File.WriteAllTextAsync(_catalogVersionPath, JsonSerializer.Serialize(BuiltInCatalogVersion), cancellationToken);

    private static LanguageCodeExample[] CreateDefaults() =>
    [
        Example(".bas", "Hello World", "Print a greeting from a BASIC program.", [], "PRINT \"Hello from BASIC!\""),
        Example(".bas", "Crypto and date/time", "Use the supported BASIC CryptoCore and DateTimeCore string functions.", ["crypto", "datetime"], "PRINT \"SHA-256: \"; SHA256$(\"hello\")\nPRINT \"Date: \"; DATEFORMAT$(DATETIME(), \"%Y-%m-%d\", 1)"),
        Example(".bas", "Read a JSON file", "Read settings.json containing {\"user\":\"Ada\"}, then retrieve the user field.", ["json"], "LET document$ = JSONLOAD$(\"settings.json\")\nPRINT JSONGET$(document$, \"user\")"),
        Example(".bas", "Command-line arguments", "Print the number of command-line arguments and the first argument when present.", ["arguments"], "PRINT ARGCOUNT()\nIF ARGCOUNT() > 0 THEN PRINT ARGV$(0)"),
        Example(".bas", "MathCore", "Evaluate square root and sine functions through the BASIC MathCore bindings.", ["math"], "PRINT SQR(81) + SIN(0.5)"),
        Example(".c", "Hello World", "A complete C11 console program.", [], "#include <stdio.h>\n\nint main(void)\n{\n    puts(\"Hello from C!\");\n    return 0;\n}"),
        Example(".c", "Parse and write CSV", "Parse a CSV record and write a correctly quoted CSV row. Required runtime functions are added automatically.", ["csv", "console"], "int main(void)\n{\n    char record[] = \"Ada,42\";\n    char *fields[2];\n    int count = rb_csv_parse(record, ',', fields, 2);\n    if (count == 2) {\n        rb_csv_write_field(fields[0], ',');\n        rb_csv_write_delimiter(',');\n        rb_csv_write_field(fields[1], ',');\n        rb_csv_write_newline();\n    }\n    return 0;\n}"),
        Example(".c", "Read a JSON file", "Read settings.json containing {\"user\":\"Ada\"} and print its user field.", ["json", "console"], "int main(void)\n{\n    char document[512];\n    char user[128];\n    if (rb_json_read_file(\"settings.json\", document, sizeof document) &&\n        rb_json_get_string(document, \"user\", user, sizeof user)) {\n        rb_console_write_text(user);\n        rb_console_newline();\n    }\n    return 0;\n}"),
        Example(".c", "Command-line arguments", "Print the argument count and first argument using ArgumentsCore.", ["arguments", "console"], "int main(void)\n{\n    int count = rb_args_count();\n    rb_console_write_integer(count, 0);\n    rb_console_newline();\n    if (count > 0) {\n        rb_console_write_text(rb_args_get(0));\n        rb_console_newline();\n    }\n    return 0;\n}"),
        Example(".c", "Date and time", "Format the current UTC time with DateTimeCore and print it with ConsoleCore.", ["datetime", "console"], "int main(void)\n{\n    char stamp[32];\n    if (rb_datetime_format(rb_datetime_now(), \"%Y-%m-%d\", stamp, sizeof stamp, 1)) {\n        rb_console_write_text(stamp);\n        rb_console_newline();\n    }\n    return 0;\n}"),
        Example(".pas", "Hello World", "A complete classic Pascal console program.", ["console"], "program Hello;\nbegin\n  writeln('Hello from Pascal!');\nend."),
        Example(".pas", "Crypto and date/time", "Use Pascal's documented CryptoCore and DateTimeCore wrappers; required runtime functions are added automatically.", ["crypto", "datetime", "console"], "program RuntimeExample;\nbegin\n  writeln('SHA-256: ', Sha256('hello'));\n  writeln('Base64: ', Base64Encode('hello'));\n  writeln('Today: ', DateTimeFormat(DateTimeNow(), '%Y-%m-%d', 1));\nend."),
        Example(".pas", "Read a JSON file", "Read settings.json containing a user field and retrieve it with JsonGet.", ["json", "console"], "program JsonExample;\nbegin\n  writeln(JsonGet(JsonLoad('settings.json'), 'user'));\nend."),
        Example(".pas", "Command-line arguments", "Print the argument count and first argument when present.", ["arguments", "console"], "program ArgumentsExample;\nbegin\n  writeln(ParamCount());\n  if ParamCount() > 0 then writeln(ParamStr(1));\nend."),
        Example(".f77", "Console output", "Print a numeric value using the supported Fortran 77 console subset.", ["console"], "      PROGRAM RUNTIMEEXAMPLE\n      INTEGER COUNT\n      COUNT = 42\n      PRINT *, COUNT\n      END PROGRAM RUNTIMEEXAMPLE"),
        Example(".alg", "Console output", "Compute and print a value using the supported ALGOL 60 subset.", ["console"], "BEGIN\n    INTEGER count;\n    count := 40 + 2;\n    PRINT(count)\nEND."),
        Example(".4th", "Console output", "Use the supported Forth stack and output words.", ["console"], ": GREETING 42 . CR ;\nGREETING"),
        Example(".b", "Console output", "Compute and print an integer in the supported B-like subset.", ["console"], "auto value;\nvalue = 40 + 2;\nprint(value);"),
        Example(".bcpl", "Console output", "Compute and print an integer in the supported BCPL subset.", ["console"], "LET VALUE = 40 + 2;\nPRINT VALUE"),
        Example(".awk", "Count input records", "Read stdin records, print each one, and report a count at EOF.", [], "BEGIN { count = 0 }\n{ print $0; count = count + 1 }\nEND { print \"records:\", count }"),
        Example(".lisp", "Console output", "Evaluate an integer expression and print its result.", [], "(setq total (+ 40 2))\n(print total)"),
        Example(".cob", "Console output", "Display text and a numeric value using the supported COBOL subset.", ["console"], "IDENTIFICATION DIVISION.\nPROGRAM-ID. RUNTIMEEXAMPLE.\nDATA DIVISION.\nWORKING-STORAGE SECTION.\n01 WS-VALUE PIC 9(4) VALUE 42.\nPROCEDURE DIVISION.\nDISPLAY \"Value: \" WS-VALUE.\nSTOP RUN."),
        Example(".plm", "Console output", "Print values using the PL/M console intrinsic.", ["console"], "DO;\n    PRINT(\"Value: \", 42);\nEND;"),
        Example(".plm", "SHA-256", "Hash a string using the PL/M CryptoCore buffer intrinsic. Required runtime functions are added automatically.", ["crypto", "console"], "DECLARE digest256(65) BYTE;\nDECLARE status INTEGER;\nDO;\n    status := CRYPTO_SHA256(\"hello\", 5, digest256, 65);\n    PRINT(\"SHA-256: \", digest256);\nEND;"),
        Example(".plm", "Read a JSON file", "Read settings.json and retrieve its user field using bounded PL/M buffers.", ["json", "console"], "DECLARE document(512) BYTE;\nDECLARE user(128) BYTE;\nDECLARE status INTEGER;\nDO;\n    status := JSON_READ_FILE(\"settings.json\", document, 512);\n    status := JSON_GET_STRING(document, \"user\", user, 128);\n    PRINT(\"User: \", user);\nEND;"),
        Example(".plm", "Command-line arguments", "Print the command-line argument count and first argument when present.", ["arguments", "console"], "DO;\n    PRINT(\"argument count: \", ARG_COUNT());\n    IF ARG_COUNT() > 0 THEN PRINT(\"first: \", ARG(0)); END;\nEND;"),
        Example(".mod", "Console output", "Write a greeting using the Modula-2 InOut module.", ["console"], "MODULE RuntimeExample;\nIMPORT InOut;\nBEGIN\n  InOut.WriteString(\"Hello from Modula-2!\");\n  InOut.WriteLn;\nEND RuntimeExample."),
        Example(".mod", "SHA-256", "Hash a string using the Modula-2 CryptoCore buffer intrinsic. Required runtime functions are added automatically.", ["crypto", "console"], "MODULE RuntimeExample;\nIMPORT InOut;\nTYPE DigestBuffer = ARRAY [0..64] OF CHAR;\nVAR Digest: DigestBuffer;\n    Status: INTEGER;\nBEGIN\n  Status := CRYPTO_SHA256(\"hello\", 5, Digest, 65);\n  InOut.WriteString(\"SHA-256 computed\");\n  InOut.WriteLn;\nEND RuntimeExample."),
        Example(".mod", "Read a JSON file", "Read settings.json and retrieve its user field using Modula-2 buffers.", ["json", "console"], "MODULE JsonExample;\nIMPORT InOut;\nTYPE DocumentBuffer = ARRAY [0..511] OF CHAR;\n     UserBuffer = ARRAY [0..127] OF CHAR;\nVAR Document: DocumentBuffer;\n    User: UserBuffer;\n    Status: INTEGER;\nBEGIN\n  Status := JSON_READ_FILE(\"settings.json\", Document, 512);\n  Status := JSON_GET_STRING(Document, \"user\", User, 128);\n  InOut.WriteString(User);\n  InOut.WriteLn;\nEND JsonExample."),
        Example(".mod", "Command-line arguments", "Print the argument count and first argument when present.", ["arguments", "console"], "MODULE ArgumentsExample;\nIMPORT InOut;\nBEGIN\n  InOut.WriteInt(ARG_COUNT(), 0);\n  InOut.WriteLn;\n  IF ARG_COUNT() > 0 THEN InOut.WriteString(ARG(0)); InOut.WriteLn END;\nEND ArgumentsExample."),
        Example(".sql", "CSV sales pipeline", "Read CSV records from stdin, group sales by region, and write the result as CSV to stdout.", ["console", "file"], "STREAM sales FROM STDIN FORMAT CSV HEADER (region TEXT, amount REAL);\nSELECT region, SUM(amount) AS total\nFROM sales\nGROUP BY region\nORDER BY total DESC\nTO STDOUT FORMAT CSV HEADER;"),
        Example(".rat", "Console output", "Write a greeting using RATFOR's mapped ConsoleCore calls.", ["console"], "rb_console_write_text(\"Hello from RATFOR!\");\nrb_console_newline();"),
        Example(".rat", "Read a JSON file", "Read settings.json and retrieve its user field using JsonCore buffer APIs.", ["json", "console"], "char document[512];\nchar user[128];\nint ok;\nok = JSON_READ_FILE(\"settings.json\", document, sizeof document);\nif (ok) ok = JSON_GET_STRING(document, \"user\", user, sizeof user);\nif (ok) { rb_console_write_text(user); rb_console_newline(); }"),
        Example(".rat", "Command-line arguments", "Print the argument count and first argument when present.", ["arguments", "console"], "rb_console_write_integer(ARG_COUNT(), 0);\nrb_console_newline();\nif (ARG_COUNT() > 0) {\n    rb_console_write_text(ARG(0));\n    rb_console_newline();\n}"),
        Example(".js", "Read and greet", "Read one line from stdin and print a greeting using the procedural JavaScript subset.", ["console"], "const name = readline();\nconsole.log(\"Hello\", name);"),
        Example(".tcl", "Console output", "Print a greeting using Tcl's string-oriented console command.", ["console"], "puts \"Hello from Tcl!\""),
        Example(".c", "Read a text file", "Read notes.txt one line at a time with FileCore and print each line with ConsoleCore.", ["file", "console"], "int main(void)\n{\n    char line[256];\n    if (rb_file_open(1, \"notes.txt\", \"I\")) {\n        while (rb_file_read_line(1, line, sizeof line)) {\n            rb_console_write_text(line);\n            rb_console_newline();\n        }\n        (void)rb_file_close(1);\n    }\n    return 0;\n}"),
        Example(".c", "MathCore", "Evaluate square root and sine through MathCore and print the result with ConsoleCore.", ["math", "console"], "int main(void)\n{\n    double value = rb_math_sqrt(81.0) + rb_math_sin(0.5);\n    rb_console_write_text(\"result: \" );\n    rb_console_write_real(value, 6);\n    rb_console_newline();\n    return 0;\n}"),
        Example(".c", "Graphics window", "Open a GraphicsCore window, draw a line, wait for the user to close it, and release resources.", ["graphics"], "int main(void)\n{\n    if (rb_graphics_init()) {\n        rb_graphics_clear(0);\n        rb_graphics_line(0, 0, 200, 120, 15);\n        rb_graphics_present();\n        rb_graphics_wait();\n        rb_graphics_close();\n    }\n    return 0;\n}"),
        Example(".c", "SQLite table", "Create and query a SQLite table; configure an sqlite3.c amalgamation in Build Options.", ["sqlite"], "int main(void)\n{\n    if (!rb_sqlite_open(\"sample.db\")) return 1;\n    if (rb_sqlite_exec(\"CREATE TABLE IF NOT EXISTS items(name TEXT);\") != SQLITE_OK) return 2;\n    if (rb_sqlite_query(\"SELECT name FROM items;\") != SQLITE_OK) return 3;\n    return rb_sqlite_close() == SQLITE_OK ? 0 : 4;\n}"),
        Example(".pas", "MathCore", "Use Pascal's MathCore bindings to evaluate square root and sine.", ["math", "console"], "program MathExample;\nbegin\n  writeln(sqrt(81) + sin(0.5));\nend."),
        Example(".plm", "Current time", "Read and print the current UTC epoch value using PL/M's DateTimeCore intrinsic.", ["datetime", "console"], "DECLARE now REAL;\nDO;\n    now := DATETIME_NOW();\n    PRINT(\"UTC epoch seconds: \", now);\nEND;"),
        Example(".mod", "MathCore", "Use Modula-2 MathLib0 bindings to evaluate square root and sine.", ["math", "console"], "MODULE MathExample;\nIMPORT InOut, MathLib0, RealInOut;\nVAR Value: REAL;\nBEGIN\n  Value := MathLib0.Sqrt(81.0) + MathLib0.Sin(0.5);\n  InOut.WriteString(\"result: \" );\n  RealInOut.WriteReal(Value);\n  InOut.WriteLn;\nEND MathExample."),
        Example(".mod", "Current time", "Read the current UTC epoch value using Modula-2's DateTimeCore intrinsic.", ["datetime", "console"], "MODULE DateTimeExample;\nIMPORT InOut, RealInOut;\nVAR Now: REAL;\nBEGIN\n  Now := DATETIME_NOW();\n  RealInOut.WriteReal(Now);\n  InOut.WriteLn;\nEND DateTimeExample."),
        Example(".sql", "Read a named CSV file", "Read sales.csv with the SQL frontend's bounded STREAM syntax and summarize sales by region.", [], "STREAM sales (region TEXT, amount REAL) FROM \"sales.csv\" FORMAT CSV HEADER;\nSELECT region, SUM(amount) AS total FROM sales GROUP BY region TO STDOUT FORMAT CSV HEADER;"),
        Example(".rat", "SHA-256", "Hash a string with RATFOR's mapped CryptoCore buffer API and print the digest.", ["crypto", "console"], "unsigned char input[] = \"hello\";\nchar digest[65];\nint ok;\nok = CRYPTO_SHA256(input, 5, digest, sizeof digest);\nif (ok) {\n    rb_console_write_text(digest);\n    rb_console_newline();\n}"),
        Example(".rat", "Formatted date", "Format the current UTC date using RATFOR's DateTimeCore API.", ["datetime", "console"], "double now;\nchar stamp[32];\nnow = DATETIME_NOW();\nif (DATETIME_FORMAT(now, \"%Y-%m-%d\", stamp, sizeof stamp, 1)) {\n    rb_console_write_text(stamp);\n    rb_console_newline();\n}"),
        Example(".tcl", "Read a name", "Prompt for and read one line from standard input with Tcl's ConsoleCore bindings.", ["console"], "puts -nonewline \"Name: \"\ngets stdin name\nputs $name"),
        Example(".lua", "Functions and numeric loops", "Define a numeric function and print its results from a Lua numeric-for loop.", [], "local limit = 3\nfunction square(value)\n    return value * value\nend\nfor i = 1, limit do\n    print(square(i))\nend"),
        Example(".rexx", "Variables and DO loop", "Use Rexx-style SAY, string variables, arithmetic, and a counted DO loop.", [], "say \"Squares:\"\ndo i = 1 to 3\n  square = i * i\n  say i square\nend\nexit 0"),
        ..CreatePolyglotExamples()
    ];

    private static LanguageCodeExample[] CreatePolyglotExamples()
    {
        HashSet<string> polyglotIds = [
            "scheme", "smalltalk", "oberon", "modula-3", "simula", "ada", "eiffel", "ocaml", "haskell", "erlang", "elixir",
            "d", "nim", "crystal", "ruby", "j", "apl", "k", "prolog", "genie", "befunge", "brainfuck"];
        return CompilerCore.Languages.Where(core => polyglotIds.Contains(core.Id)).SelectMany(core =>
        {
            string manual = core.GetManualMarkdown();
            string fence = $"```{core.Id}";
            int fenceStart = manual.IndexOf(fence, StringComparison.Ordinal);
            int sourceStart = fenceStart < 0 ? -1 : manual.IndexOf('\n', fenceStart + fence.Length);
            int sourceEnd = sourceStart < 0 ? -1 : manual.IndexOf("\n```", sourceStart, StringComparison.Ordinal);
            if (sourceStart < 0 || sourceEnd < 0)
                throw new InvalidOperationException($"The {core.Name} manual does not contain its starter example.");
            string source = manual[(sourceStart + 1)..sourceEnd].TrimEnd('\r');
            var examples = new List<LanguageCodeExample>
            {
                Example(core.SourceExtensions.First(), "Hello World", $"Compile a starter console program in the bounded {core.Name} dialect.", [], source)
            };
            if (core.Id == "d")
            {
                int objectFence = manual.IndexOf(fence, sourceEnd + 4, StringComparison.Ordinal);
                int objectStart = objectFence < 0 ? -1 : manual.IndexOf('\n', objectFence + fence.Length);
                int objectEnd = objectStart < 0 ? -1 : manual.IndexOf("\n```", objectStart, StringComparison.Ordinal);
                if (objectStart < 0 || objectEnd < 0)
                    throw new InvalidOperationException("The D manual does not contain its class/interface example.");
                string objectSource = manual[(objectStart + 1)..objectEnd].TrimEnd('\r');
                examples.Add(Example(core.SourceExtensions.First(), "Classes and interfaces", "Construct a class and dispatch a method through an interface in the bounded D dialect.", [], objectSource));
            }
            return examples;
        }).ToArray();
    }

    private static LanguageCodeExample Example(string extension, string name, string description,
        IReadOnlyList<string> runtimeCoreIds, string source)
    {
        ILanguageCore core = CompilerCore.GetLanguage(extension);
        return new LanguageCodeExample(core.Id, core.Name, extension, name, description, runtimeCoreIds, source);
    }

    private static void Validate(IReadOnlyList<LanguageCodeExample> examples)
    {
        if (examples.Count == 0) throw new JsonException("The language example catalog must contain at least one example.");
        HashSet<string> ids = [];
        foreach (LanguageCodeExample example in examples)
        {
            if (string.IsNullOrWhiteSpace(example.LanguageId) || string.IsNullOrWhiteSpace(example.LanguageName) ||
                string.IsNullOrWhiteSpace(example.Extension) || string.IsNullOrWhiteSpace(example.Name) ||
                string.IsNullOrWhiteSpace(example.Description) || string.IsNullOrWhiteSpace(example.Source))
                throw new JsonException("Every language example must have a language, extension, name, description, and source.");
            if (example.RuntimeCoreIds is null)
                throw new JsonException($"Language example '{example.Name}' must include a runtime core ID list.");
            if (!CompilerCore.IsSupportedExtension(example.Extension) ||
                !string.Equals(CompilerCore.GetLanguage(example.Extension).Id, example.LanguageId, StringComparison.OrdinalIgnoreCase))
                throw new JsonException($"Language example '{example.Name}' references an unsupported or mismatched language extension '{example.Extension}'.");
            string id = $"{example.LanguageId}:{example.Name}";
            if (!ids.Add(id)) throw new JsonException($"Duplicate language example name '{example.Name}' for language '{example.LanguageName}'.");
            foreach (string runtimeCoreId in example.RuntimeCoreIds)
                if (!CompilerCore.RuntimeCoreDefinitions.Any(core => string.Equals(core.Id, runtimeCoreId, StringComparison.OrdinalIgnoreCase)))
                    throw new JsonException($"Language example '{example.Name}' references unknown runtime core '{runtimeCoreId}'.");
        }
    }
}
