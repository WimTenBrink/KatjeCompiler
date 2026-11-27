namespace KatjeCompiler.Services;

internal static class NativeLibraryDefaults
{
    public const string DefaultProjectRoot = @"C:\KatjeCompiler";

    public static string? FindSqliteAmalgamationPath(string? projectRoot = null)
    {
        foreach (string librariesDirectory in GetLibrariesDirectories(projectRoot))
        {
            string directPath = Path.Combine(librariesDirectory, "sqlite3.c");
            if (HasSqliteHeader(directPath)) return directPath;

            foreach (string directory in Directory.EnumerateDirectories(librariesDirectory, "sqlite-amalgamation-*")
                .OrderByDescending(static path => path, StringComparer.OrdinalIgnoreCase))
            {
                string candidate = Path.Combine(directory, "sqlite3.c");
                if (HasSqliteHeader(candidate)) return candidate;
            }
        }

        return null;
    }

    public static (string? IncludeDirectory, string? LibraryDirectory) FindSdl2Sdk(string? projectRoot = null)
    {
        foreach (string librariesDirectory in GetLibrariesDirectories(projectRoot))
        {
            var sdk = Directory.EnumerateDirectories(librariesDirectory, "SDL2-*")
                .Select(static path => (Path: path, Version: GetSdl2Version(path)))
                .Where(static item => item.Version is not null)
                .OrderByDescending(static item => item.Version)
                .FirstOrDefault(item =>
                {
                    string includeDirectory = Path.Combine(item.Path, "include");
                    string libraryDirectory = Path.Combine(item.Path, "lib", "x64");
                    return File.Exists(Path.Combine(includeDirectory, "SDL2", "SDL.h")) &&
                        File.Exists(Path.Combine(libraryDirectory, "SDL2.lib"));
                });

            if (sdk.Path is not null)
                return (Path.Combine(sdk.Path, "include"), Path.Combine(sdk.Path, "lib", "x64"));
        }

        return (null, null);
    }

    public static string? Sdl2PathForTarget(string? path, bool usesWsl)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        bool isWindowsDrivePath = path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' &&
            path[2] is '\\' or '/';
        return usesWsl && isWindowsDrivePath ? null : path;
    }

    private static IEnumerable<string> GetLibrariesDirectories(string? projectRoot)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(projectRoot)) candidates.Add(Path.Combine(projectRoot, "Libraries"));
        candidates.Add(Path.Combine(AppContext.BaseDirectory, "Libraries"));
        candidates.Add(Path.Combine(DefaultProjectRoot, "Libraries"));

        return candidates.Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(Directory.Exists);
    }

    private static bool HasSqliteHeader(string sourcePath) => File.Exists(sourcePath) &&
        File.Exists(Path.Combine(Path.GetDirectoryName(sourcePath)!, "sqlite3.h"));

    private static Version? GetSdl2Version(string directory)
    {
        string name = Path.GetFileName(directory);
        return name.StartsWith("SDL2-", StringComparison.OrdinalIgnoreCase) &&
            Version.TryParse(name[5..], out Version? version) ? version : null;
    }
}
