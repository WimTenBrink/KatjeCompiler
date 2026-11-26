namespace Browser;

public static class CompilerCore
{
    static CompilerCore()
    {
        LanguageCoreRegistry.Register(
            new KatjeCompiler.Core.BasicLanguageCore(),
            new CLanguageCore(), new PascalLanguageCore(), new Fortran77LanguageCore(),
            new Algol60LanguageCore(), new ForthLanguageCore(), new BLanguageCore(),
            new BcplLanguageCore(), new AwkLanguageCore(), new LispLanguageCore(),
            new CobolLanguageCore(), new PlmLanguageCore(), new Modula2LanguageCore(),
            new SqlLanguageCore(), new RatforLanguageCore(), new JavaScriptLanguageCore(),
            new LuaCore.LuaLanguageCore(), new RexxCore.RexxLanguageCore(), new TclLanguageCore());
    }

    public static IReadOnlyCollection<ILanguageCore> Languages => LanguageCoreRegistry.AllCores;
    public static IReadOnlyCollection<RuntimeCoreDefinition> RuntimeCoreDefinitions => ProjectRuntimeCoreCatalog.CreateComposer().Definitions;
    public static IReadOnlyCollection<RuntimeCoreLanguageBinding> RuntimeLanguageBindings => RuntimeCoreDefinitions
        .SelectMany(core => core.LanguageBindings.Select(binding => new RuntimeCoreLanguageBinding(core.Id, binding.Key, binding.Value)))
        .ToArray();
    public static IReadOnlyList<string> DefaultRuntimeCoreIds => ProjectRuntimeCoreCatalog.DefaultCoreIds;
    public static IReadOnlyList<string> GetRuntimeCompletionWords(string languageId) => ProjectRuntimeCoreCatalog.CompletionWords(languageId);

    public static ILanguageCore GetLanguage(string sourceExtension) => LanguageCoreRegistry.GetForExtension(sourceExtension);
    public static bool IsSupportedExtension(string sourceExtension) => LanguageCoreRegistry.IsSupportedExtension(sourceExtension);

    public static string NormalizeSourceExtension(string sourceExtension)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceExtension);
        string normalized = sourceExtension.StartsWith('.') ? sourceExtension.ToLowerInvariant() : $".{sourceExtension.ToLowerInvariant()}";
        return IsSupportedExtension(normalized)
            ? normalized
            : throw new ArgumentException($"No language core supports the '{normalized}' source extension.", nameof(sourceExtension));
    }

    public static string TranslateToC(string sourceExtension, string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        string extension = NormalizeSourceExtension(sourceExtension);
        return extension == ".c" ? source : GetLanguage(extension).GenerateC(source);
    }

    public static RuntimeCoreBuildPlan CreateRuntimeBuildPlan(KatjeCompilerProjectConfiguration configuration, string? sourceExtension = null) =>
        ProjectRuntimeCoreCatalog.CreateBuildPlan(configuration, sourceExtension);

    public static string ComposeCSource(string translatedC, RuntimeCoreBuildPlan plan, KatjeCompilerProjectConfiguration configuration,
        bool optimizeGeneratedC = true) => ProjectRuntimeCoreCatalog.ComposeSource(translatedC, plan, configuration, optimizeGeneratedC);

    public static Task PrepareRuntimeDependenciesAsync(KatjeCompilerProjectConfiguration configuration, string sourceDirectory,
        CancellationToken cancellationToken) => ProjectRuntimeCoreCatalog.PrepareDependenciesAsync(configuration, sourceDirectory, cancellationToken);

    public static string GenerateC(string sourceExtension, string source, KatjeCompilerProjectConfiguration configuration,
        bool optimizeGeneratedC = true)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        string translated = TranslateToC(sourceExtension, source);
        RuntimeCoreBuildPlan plan = CreateRuntimeBuildPlan(configuration, sourceExtension);
        return ComposeCSource(translated, plan, configuration, optimizeGeneratedC);
    }
}
