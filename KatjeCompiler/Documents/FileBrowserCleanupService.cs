using KatjeCompiler.UI;

namespace KatjeCompiler.Documents;

public sealed record KatjeCompilerFileCleanupRule(string Name, string Pattern, bool Enabled = true);
public sealed record FileCleanupFailure(string Path, Exception Exception);
public sealed record FileCleanupResult(int DeletedCount, IReadOnlyList<FileCleanupFailure> Failures);

public static class FileBrowserCleanupService
{
    public static Task<FileCleanupResult> DeleteMatchingFilesAsync(string folder,
        IReadOnlyList<KatjeCompilerFileCleanupRule> rules, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentNullException.ThrowIfNull(rules);
        string fullFolder = Path.GetFullPath(folder);
        if (!Directory.Exists(fullFolder))
            throw new DirectoryNotFoundException($"The folder does not exist: {fullFolder}");
        KatjeCompilerFileCleanupRule[] enabledRules = rules.Where(rule => rule.Enabled).ToArray();
        return Task.Run(() => DeleteMatchingFiles(fullFolder, enabledRules, cancellationToken), cancellationToken);
    }

    private static FileCleanupResult DeleteMatchingFiles(string folder, IReadOnlyList<KatjeCompilerFileCleanupRule> rules,
        CancellationToken cancellationToken)
    {
        var failures = new List<FileCleanupFailure>();
        int deletedCount = 0;
        string[] paths = Directory.EnumerateFiles(folder).ToArray();
        foreach (string path in paths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string name = Path.GetFileName(path);
            bool deleteFile = rules.Any(rule => System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(rule.Pattern, name, ignoreCase: true));
            if (deleteFile)
            {
                try
                {
                    File.Delete(path);
                    deletedCount++;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                {
                    failures.Add(new FileCleanupFailure(path, exception));
                }
            }

            string zoneStream = $"{path}:Zone.Identifier";
            bool deleteZoneStream = rules.Any(rule => System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(
                rule.Pattern, $"{name}:Zone.Identifier", ignoreCase: true));
            if (deleteZoneStream && File.Exists(zoneStream))
            {
                try
                {
                    File.Delete(zoneStream);
                    deletedCount++;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                {
                    failures.Add(new FileCleanupFailure(zoneStream, exception));
                }
            }
        }
        return new FileCleanupResult(deletedCount, failures);
    }
}
