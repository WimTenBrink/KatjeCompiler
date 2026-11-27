namespace KatjeCompiler.Services;

public sealed record BasicCompilerSettings(
    string CompilerPath = "",
    string TargetTriple = "",
    string Sysroot = "",
    string Sdl2IncludeDirectory = "",
    string Sdl2LibraryDirectory = "",
    string ProjectRoot = NativeLibraryDefaults.DefaultProjectRoot,
    string WslDistribution = "",
    string WslCompilerPath = "clang",
    string DefaultTargetPlatform = "Windows");

public sealed class BasicCompilerSettingsService(string settingsDirectory)
{
    private readonly string _settingsPath = Path.Combine(settingsDirectory, "compiler-settings.json");

    public async Task<BasicCompilerSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_settingsPath)) return ApplyAvailableLibraries(new BasicCompilerSettings());
        string json = await File.ReadAllTextAsync(_settingsPath, cancellationToken).ConfigureAwait(false);
        BasicCompilerSettings settings = JsonSerializer.Deserialize<BasicCompilerSettings>(json)
            ?? throw new JsonException("The KatjeCompiler compiler settings file is empty or invalid.");
        return ApplyAvailableLibraries(settings);
    }

    private static BasicCompilerSettings ApplyAvailableLibraries(BasicCompilerSettings settings)
    {
        string projectRoot = string.IsNullOrWhiteSpace(settings.ProjectRoot)
            ? NativeLibraryDefaults.DefaultProjectRoot
            : settings.ProjectRoot;
        (string? includeDirectory, string? libraryDirectory) = NativeLibraryDefaults.FindSdl2Sdk(projectRoot);
        return settings with
        {
            ProjectRoot = projectRoot,
            Sdl2IncludeDirectory = string.IsNullOrWhiteSpace(settings.Sdl2IncludeDirectory)
                ? includeDirectory ?? string.Empty
                : settings.Sdl2IncludeDirectory,
            Sdl2LibraryDirectory = string.IsNullOrWhiteSpace(settings.Sdl2LibraryDirectory)
                ? libraryDirectory ?? string.Empty
                : settings.Sdl2LibraryDirectory
        };
    }

    public async Task SaveAsync(BasicCompilerSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        string directory = Path.GetDirectoryName(_settingsPath)
            ?? throw new InvalidOperationException("The compiler settings path has no parent directory.");
        Directory.CreateDirectory(directory);
        string json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(_settingsPath, json, cancellationToken).ConfigureAwait(false);
    }
}
