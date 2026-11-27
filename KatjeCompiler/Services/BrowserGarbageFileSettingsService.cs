namespace KatjeCompiler.Services;

using KatjeCompiler.Documents;

public sealed class BrowserGarbageFileSettingsService(string settingsDirectory)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _settingsPath = Path.Combine(Path.GetFullPath(settingsDirectory), "garbage-file-rules.json");
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<IReadOnlyList<KatjeCompilerFileCleanupRule>> LoadRulesAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(_settingsPath))
                return DefaultRules;
            string json = await File.ReadAllTextAsync(_settingsPath, cancellationToken);
            List<KatjeCompilerFileCleanupRule> rules = JsonSerializer.Deserialize<List<KatjeCompilerFileCleanupRule>>(json)
                ?? throw new JsonException("The garbage-file rules document contains no rule list.");
            ValidateRules(rules);
            return rules;
        }
        finally { _gate.Release(); }
    }

    public async Task SaveRulesAsync(IReadOnlyList<KatjeCompilerFileCleanupRule> rules, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rules);
        KatjeCompilerFileCleanupRule[] validatedRules = rules.ToArray();
        ValidateRules(validatedRules);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
            string json = JsonSerializer.Serialize(validatedRules, JsonOptions);
            await File.WriteAllTextAsync(_settingsPath, json, cancellationToken);
        }
        finally { _gate.Release(); }
    }

    public static IReadOnlyList<KatjeCompilerFileCleanupRule> DefaultRules =>
    [
        new("Windows thumbnail cache", "Thumbs.db"),
        new("Extended Windows thumbnail cache", "ehthumbs.db"),
        new("macOS Finder metadata", ".DS_Store"),
        new("Windows folder settings", "desktop.ini", Enabled: false),
        new("Windows download zone sidecars", "*:Zone.Identifier"),
        new("Paint Shop Pro browse cache", "*.JBF"),
        new("Office temporary lock files", "~$*", Enabled: false)
    ];

    private static void ValidateRules(IReadOnlyList<KatjeCompilerFileCleanupRule> rules)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (KatjeCompilerFileCleanupRule? rule in rules)
        {
            if (rule is null || string.IsNullOrWhiteSpace(rule.Name) || rule.Name.Trim().Length > 100)
                throw new ArgumentException("Every cleanup rule needs a name of 1 to 100 characters.", nameof(rules));
            if (string.IsNullOrWhiteSpace(rule.Pattern) || rule.Pattern.Length > 255 ||
                rule.Pattern.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]) >= 0 ||
                rule.Pattern is "." or "..")
                throw new ArgumentException($"The pattern for '{rule.Name}' must match file names only and cannot contain a folder path.", nameof(rules));
            if (!names.Add(rule.Name.Trim()))
                throw new ArgumentException($"A cleanup rule named '{rule.Name.Trim()}' already exists.", nameof(rules));
        }
    }
}
