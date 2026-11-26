namespace Browser;

public sealed record KatjeCompilerProjectConfiguration(
    string TargetPlatform = "Windows",
    IReadOnlyList<string>? EnabledRuntimeCores = null,
    int ScreenWidth = 640,
    int ScreenHeight = 480,
    string? SqliteAmalgamationPath = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<string> RuntimeCoreIds => EnabledRuntimeCores ?? ProjectRuntimeCoreCatalog.DefaultCoreIds;
}
