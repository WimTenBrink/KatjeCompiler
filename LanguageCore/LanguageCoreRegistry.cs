namespace KatjeCompiler;

public static class LanguageCoreRegistry
{
    private static readonly Dictionary<string, ILanguageCore> Cores = new(StringComparer.OrdinalIgnoreCase);

    public static void Register(params ILanguageCore[] cores)
    {
        ArgumentNullException.ThrowIfNull(cores);
        foreach (ILanguageCore core in cores)
            foreach (string extension in core.SourceExtensions)
                Cores[extension.StartsWith('.') ? extension : $".{extension}"] = core;
    }

    public static IReadOnlyCollection<ILanguageCore> AllCores => Cores.Values.DistinctBy(core => core.Id, StringComparer.OrdinalIgnoreCase).ToArray();

    public static bool IsSupportedExtension(string extension)
    {
        if (string.IsNullOrWhiteSpace(extension)) return false;
        string normalized = extension.StartsWith('.') ? extension : $".{extension}";
        return Cores.ContainsKey(normalized);
    }

    public static ILanguageCore GetForExtension(string extension)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(extension);
        string normalized = extension.StartsWith('.') ? extension : $".{extension}";
        return Cores.TryGetValue(normalized, out ILanguageCore? core)
            ? core
            : throw new NotSupportedException($"No language core is registered for '{extension}'.");
    }
}
