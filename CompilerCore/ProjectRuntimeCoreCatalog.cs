namespace Browser;

public static class ProjectRuntimeCoreCatalog
{
    public static IReadOnlyList<IRuntimeCore> CreateCores() =>
    [
        new MathRuntimeCore(), new ConsoleRuntimeCore(), new GraphicsRuntimeCore(),
        new SqliteRuntimeCore(), new FileRuntimeCore(), new ArgumentsRuntimeCore(),
        new CsvRuntimeCore(), new JsonRuntimeCore(), new DateTimeRuntimeCore(),
        new CryptoRuntimeCore(), new IntegersRuntimeCore(), new FloatingPointRuntimeCore(),
        new BooleansRuntimeCore(), new StringsRuntimeCore(), new RegexRuntimeCore(), new RandomRuntimeCore()
    ];

    public static RuntimeCoreComposer CreateComposer() => new(CreateCores());

    public static IReadOnlyList<string> DefaultCoreIds => ["math", "console", "file", "arguments", "csv", "json", "datetime", "crypto"];

    public static RuntimeCoreBuildPlan CreateBuildPlan(KatjeCompilerProjectConfiguration configuration, string? sourceExtension = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        RuntimeCoreComposer composer = CreateComposer();
        if (sourceExtension is not null)
        {
            ILanguageCore language = CompilerCore.GetLanguage(sourceExtension);
            HashSet<string> supportedCoreIds = language.SupportedRuntimeCoreIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
            HashSet<string> boundCoreIds = CreateCores()
                .Where(core => core.LanguageBindings.ContainsKey(language.Id))
                .Select(core => core.Definition.Id)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            string[] unsupportedCoreNames = composer.Definitions
                .Where(core => configuration.RuntimeCoreIds.Contains(core.Id, StringComparer.OrdinalIgnoreCase)
                    && (!supportedCoreIds.Contains(core.Id) || !boundCoreIds.Contains(core.Id)))
                .Select(core => core.Name).Order(StringComparer.OrdinalIgnoreCase).ToArray();
            if (unsupportedCoreNames.Length > 0)
                throw new InvalidOperationException($"The project setup includes runtime libraries not supported by {language.Name}: {string.Join(", ", unsupportedCoreNames)}. Disable them on the Setup page and save the project configuration.");
        }
        return composer.CreateBuildPlan(configuration.RuntimeCoreIds, CreateContext(configuration) with { LanguageId = sourceExtension is null ? "c" : CompilerCore.GetLanguage(sourceExtension).Id });
    }

    public static string ComposeSource(string languageGeneratedC, RuntimeCoreBuildPlan plan, KatjeCompilerProjectConfiguration configuration, bool optimizeGeneratedC = true)
    {
        ArgumentNullException.ThrowIfNull(languageGeneratedC);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(configuration);
        string callerSource = plan.IncludedCoreIds.Contains("arguments", StringComparer.OrdinalIgnoreCase)
            && Regex.IsMatch(languageGeneratedC, @"\b(?:rb_args_(?:count|get|has_flag|option|init)|rb_env_get)\s*\(", RegexOptions.CultureInvariant)
                ? InitializeArguments(languageGeneratedC)
                : languageGeneratedC;
        RuntimeCoreContext context = CreateContext(configuration) with { LanguageId = plan.LanguageId };
        IReadOnlyList<IRuntimeCore> cores = CreateCores();
        var included = plan.IncludedCoreIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        string languageId = plan.LanguageId;
        IRuntimeCore[] includedCores = plan.IncludedCoreIds
            .Select(coreId => cores.Single(item => item.Definition.Id.Equals(coreId, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        var featureBindings = new Dictionary<string, RuntimeLanguageBinding>(StringComparer.OrdinalIgnoreCase);
        var requestedFeatures = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var runtimeSources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var alreadyImplemented = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (IRuntimeCore core in includedCores)
        {
            bool[] apiDefinitions = core.Definition.ApiFunctions.Select(function => IsFunctionDefined(callerSource, function)).ToArray();
            if (apiDefinitions.All(defined => defined))
            {
                alreadyImplemented.Add(core.Definition.Id);
                continue;
            }
            if (apiDefinitions.Any(defined => defined))
                throw new InvalidOperationException($"The C source contains only part of the '{core.Definition.Name}' runtime core. Remove the partial runtime helpers or restore the complete generated source before compiling.");
            if (!core.LanguageBindings.TryGetValue(languageId, out Func<RuntimeLanguageBinding>? getBinding))
                throw new InvalidOperationException($"Runtime core '{core.Definition.Name}' does not provide bindings for {languageId}.");

            RuntimeLanguageBinding binding = getBinding();
            featureBindings.Add(core.Definition.Id, binding);
            requestedFeatures.Add(core.Definition.Id, GetReferencedFeatures(binding, callerSource));
        }

        string combinedReferences;
        while (true)
        {
            runtimeSources.Clear();
            foreach (IRuntimeCore core in includedCores)
            {
                if (alreadyImplemented.Contains(core.Definition.Id)) continue;
                string generated = core.GenerateC(context, languageId, requestedFeatures[core.Definition.Id]);
                if (!string.IsNullOrWhiteSpace(generated)) runtimeSources.Add(core.Definition.Id, generated);
            }

            string currentRuntimeSource = string.Join(Environment.NewLine, runtimeSources.Values);
            combinedReferences = $"{callerSource}{Environment.NewLine}{currentRuntimeSource}";
            bool addedFeature = false;
            foreach ((string coreId, RuntimeLanguageBinding binding) in featureBindings)
            {
                HashSet<string> newlyReferenced = GetReferencedFeatures(binding, combinedReferences);
                newlyReferenced.ExceptWith(requestedFeatures[coreId]);
                if (newlyReferenced.Count == 0) continue;
                requestedFeatures[coreId].UnionWith(newlyReferenced);
                addedFeature = true;
            }
            if (!addedFeature) break;
        }

        string[] missing = cores.Where(core => !included.Contains(core.Definition.Id))
            .Where(core => core.Definition.ApiFunctions.Any(function => IsFunctionReferenced(combinedReferences, function)
                && !IsFunctionDefined(combinedReferences, function)))
            .Select(core => core.Definition.Name).ToArray();
        if (missing.Length > 0)
            throw new InvalidOperationException($"Generated C requires runtime library {string.Join(", ", missing)}. Enable the required library on the project's Setup page and try again.");

        string runtimeSource = string.Join(Environment.NewLine, runtimeSources.Values);
        string prunedRuntime = CSourceOptimizer.GroupRuntimeSections(
            CSourceOptimizer.PruneRuntime(runtimeSource, callerSource));
        string combined = string.IsNullOrWhiteSpace(prunedRuntime)
            ? callerSource
            : $"{prunedRuntime}{Environment.NewLine}{callerSource}";
        return optimizeGeneratedC ? CSourceOptimizer.Minimize(combined) : CSourceOptimizer.DeduplicateIncludes(combined);
    }

    private static string InitializeArguments(string source)
    {
        Match main = Regex.Match(source, @"(?m)(?<signature>\bint\s+main\s*\()(?<parameters>[^)]*)(?<close>\)\s*\{)", RegexOptions.CultureInvariant);
        if (!main.Success) throw new InvalidOperationException("The arguments runtime requires a generated int main(void) or int main(argc, argv) entry point.");
        string parameters = main.Groups["parameters"].Value.Trim();
        string signature = main.Groups["signature"].Value;
        string replacement;
        if (parameters.Length == 0 || parameters.Equals("void", StringComparison.Ordinal)) replacement = $"{signature}int argc, char **argv{main.Groups["close"].Value}";
        else if (Regex.IsMatch(parameters, @"^\s*int\s+argc\s*,\s*char\s*\*+\s*argv\s*(?:\[\s*\])?\s*$", RegexOptions.CultureInvariant)) replacement = main.Value;
        else throw new InvalidOperationException("The arguments runtime requires main parameters named int argc and char **argv.");
        int openingBrace = replacement.LastIndexOf('{');
        string initializedHeader = replacement[..(openingBrace + 1)];
        return source[..main.Index] + initializedHeader + Environment.NewLine + "    rb_args_init(argc, argv);" + source[(main.Index + main.Length)..];
    }

    private static RuntimeCoreContext CreateContext(KatjeCompilerProjectConfiguration configuration) => new(
        configuration.TargetPlatform,
        configuration.ScreenWidth,
        configuration.ScreenHeight,
        configuration.RuntimeCoreIds.Contains("graphics", StringComparer.OrdinalIgnoreCase),
        configuration.SqliteAmalgamationPath);

    private static bool IsFunctionDefined(string source, string functionName) =>
        Regex.IsMatch(source, $@"(?m)^[ \t]*static\b[^\r\n;{{}}]*\b{Regex.Escape(functionName)}\s*\([^;\r\n{{}}]*\)\s*\{{", RegexOptions.CultureInvariant);

    private static bool IsFunctionReferenced(string source, string functionName) =>
        Regex.IsMatch(source, $@"\b{Regex.Escape(functionName)}\s*\(", RegexOptions.CultureInvariant);

    private static bool IsTypeReferenced(string source, string generatedCType) =>
        Regex.IsMatch(source, $@"(?<![A-Za-z0-9_]){Regex.Escape(generatedCType)}(?![A-Za-z0-9_])", RegexOptions.CultureInvariant);

    private static HashSet<string> GetReferencedFeatures(RuntimeLanguageBinding binding, string source)
    {
        HashSet<string> usedFeatures = binding.Members
            .Where(member => member.GeneratedCName is not null && IsFunctionReferenced(source, member.GeneratedCName))
            .Select(member => member.GeneratedCName!)
            .ToHashSet(StringComparer.Ordinal);
        foreach (RuntimeLanguageType type in binding.DataTypes.Values
            .Where(type => type.EmitC is not null || !string.IsNullOrWhiteSpace(type.GeneratedCDeclaration)))
            if (IsTypeReferenced(source, type.GeneratedCType)) usedFeatures.Add(type.Name);
        return usedFeatures;
    }

    public static IReadOnlyList<string> CompletionWords(string languageId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(languageId);
        return CreateCores()
            .Where(core => core.LanguageBindings.TryGetValue(languageId, out _))
            .SelectMany(core => core.LanguageBindings[languageId]().Methods.Keys)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static async Task PrepareDependenciesAsync(KatjeCompilerProjectConfiguration configuration, string sourceDirectory, CancellationToken cancellationToken)
    {
        if (!configuration.RuntimeCoreIds.Contains("sqlite", StringComparer.OrdinalIgnoreCase)) return;
        string sqliteSource = Path.GetFullPath(configuration.SqliteAmalgamationPath
            ?? throw new InvalidOperationException("The SQLite runtime requires a configured sqlite3.c amalgamation file."));
        if (!File.Exists(sqliteSource)) throw new FileNotFoundException("The configured SQLite amalgamation was not found.", sqliteSource);
        string sqliteHeader = Path.Combine(Path.GetDirectoryName(sqliteSource)!, "sqlite3.h");
        if (!File.Exists(sqliteHeader)) throw new FileNotFoundException("The configured SQLite amalgamation directory must also contain sqlite3.h.", sqliteHeader);
        Directory.CreateDirectory(sourceDirectory);
        await CopyDependencyAsync(sqliteSource, Path.Combine(sourceDirectory, "sqlite3.c"), cancellationToken).ConfigureAwait(false);
        await CopyDependencyAsync(sqliteHeader, Path.Combine(sourceDirectory, "sqlite3.h"), cancellationToken).ConfigureAwait(false);
    }

    private static async Task CopyDependencyAsync(string sourcePath, string targetPath, CancellationToken cancellationToken)
    {
        if (string.Equals(sourcePath, targetPath, StringComparison.OrdinalIgnoreCase)) return;
        await using FileStream source = new(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using FileStream destination = new(targetPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await source.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
    }
}
