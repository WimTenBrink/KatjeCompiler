namespace KatjeCompiler;

public sealed record KatjeCompilerProjectConfiguration(
    string TargetPlatform = "Windows",
    int ScreenWidth = 640,
    int ScreenHeight = 480,
    string? SqliteAmalgamationPath = null);
