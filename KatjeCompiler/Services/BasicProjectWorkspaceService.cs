namespace KatjeCompiler.Services;

public sealed record ExistingProject(string Name, string Language, string SourcePath);

public sealed class BasicProjectWorkspaceService
{
    public string GetProjectDirectory(BasicCompilerSettings settings, string projectName) =>
        GetProjectDirectory(settings, projectName, ".bas");

    public string GetProjectDirectory(BasicCompilerSettings settings, string projectName, string extension)
    {
        string name = ValidateProjectName(projectName);
        string normalizedExtension = NormalizeSourceExtension(extension);
        string root = GetRootDirectory(settings);
        string languageDirectory = GetLanguageDirectory(settings, normalizedExtension);
        string languageProjectDirectory = Path.Combine(languageDirectory, name);
        if (Directory.Exists(languageProjectDirectory)) return languageProjectDirectory;

        string legacyProjectDirectory = Path.Combine(root, name);
        string legacySourcePath = Path.Combine(legacyProjectDirectory, "src", name + normalizedExtension);
        return File.Exists(legacySourcePath) ? legacyProjectDirectory : languageProjectDirectory;
    }

    public string GetLanguageDirectory(BasicCompilerSettings settings, string extension)
    {
        ILanguageCore language = CompilerCore.GetLanguage(NormalizeSourceExtension(extension));
        return Path.Combine(GetRootDirectory(settings), GetLanguageFolderName(language));
    }

    public static string GetLanguageFolderName(ILanguageCore language)
    {
        ArgumentNullException.ThrowIfNull(language);
        string languageName = language.Id switch
        {
            "basic" => "Basic",
            "pascal" => "Pascal",
            "c" => "C",
            _ => language.Name.Split(" (", 2, StringSplitOptions.None)[0].Trim()
        };
        string folderName = string.Concat(languageName.Select(character =>
            Path.GetInvalidFileNameChars().Contains(character) || character is '/' or '\\' ? '-' : character));
        if (languageName.Where(char.IsLetter).All(char.IsUpper))
            folderName = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(folderName.ToLowerInvariant());
        folderName = folderName.Trim().TrimEnd('.', ' ');
        if (string.IsNullOrWhiteSpace(folderName))
            throw new InvalidOperationException($"The language '{languageName}' does not have a usable workspace folder name.");
        return folderName;
    }

    public static void EnsurePlatformBinaryDirectories(string projectDirectory)
    {
        Directory.CreateDirectory(Path.Combine(projectDirectory, "bin", "Windows"));
        Directory.CreateDirectory(Path.Combine(projectDirectory, "bin", "Linux"));
    }

    public string GetConfigurationPath(BasicCompilerSettings settings, string projectName) =>
        GetConfigurationPath(settings, projectName, ".bas");

    public string GetConfigurationPath(BasicCompilerSettings settings, string projectName, string extension) =>
        Path.Combine(GetProjectDirectory(settings, projectName, extension), "katjecompiler-project.json");

    public Task<KatjeCompilerProjectConfiguration> LoadConfigurationAsync(BasicCompilerSettings settings, string projectName,
        CancellationToken cancellationToken = default) => LoadConfigurationAsync(settings, projectName, ".bas", cancellationToken);

    public async Task<KatjeCompilerProjectConfiguration> LoadConfigurationAsync(BasicCompilerSettings settings, string projectName,
        string extension, CancellationToken cancellationToken = default)
    {
        string path = GetConfigurationPath(settings, projectName, extension);
        if (!File.Exists(path))
        {
            string legacyPath = Path.Combine(GetProjectDirectory(settings, projectName, extension), "retrobasic-project.json");
            if (!File.Exists(legacyPath)) return new KatjeCompilerProjectConfiguration();
            path = legacyPath;
        }
        string json = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        KatjeCompilerProjectConfiguration configuration = JsonSerializer.Deserialize<KatjeCompilerProjectConfiguration>(json)
            ?? throw new JsonException($"Project configuration is empty or invalid: {path}");
        ValidateTargetPlatform(configuration.TargetPlatform);
        return configuration;
    }

    public Task SaveConfigurationAsync(BasicCompilerSettings settings, string projectName, string targetPlatform,
        CancellationToken cancellationToken = default) => SaveConfigurationAsync(settings, projectName, ".bas", targetPlatform, cancellationToken);

    public async Task SaveConfigurationAsync(BasicCompilerSettings settings, string projectName, string extension,
        string targetPlatform, CancellationToken cancellationToken = default)
    {
        ValidateTargetPlatform(targetPlatform);
        KatjeCompilerProjectConfiguration current = await LoadConfigurationAsync(settings, projectName, extension, cancellationToken).ConfigureAwait(false);
        await SaveConfigurationAsync(settings, projectName, extension, current with { TargetPlatform = targetPlatform }, cancellationToken).ConfigureAwait(false);
    }

    public Task SaveConfigurationAsync(BasicCompilerSettings settings, string projectName,
        KatjeCompilerProjectConfiguration configuration, CancellationToken cancellationToken = default) =>
        SaveConfigurationAsync(settings, projectName, ".bas", configuration, cancellationToken);

    public async Task SaveConfigurationAsync(BasicCompilerSettings settings, string projectName, string extension,
        KatjeCompilerProjectConfiguration configuration, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ValidateTargetPlatform(configuration.TargetPlatform);
        _ = CompilerCore.CreateRuntimeBuildPlan(configuration);
        string path = GetConfigurationPath(settings, projectName, extension);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string json = JsonSerializer.Serialize(configuration, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(path, json, cancellationToken).ConfigureAwait(false);
    }

    public static void ValidateTargetPlatform(string targetPlatform)
    {
        if (targetPlatform is not ("Windows" or "Linux"))
            throw new ArgumentException("The project target must be Windows or Linux.", nameof(targetPlatform));
    }

    public string GetSourcePath(BasicCompilerSettings settings, string projectName, string extension = ".bas") =>
        Path.Combine(GetProjectDirectory(settings, projectName, extension), "src", ValidateProjectName(projectName) + NormalizeSourceExtension(extension));

    public static string NormalizeSourceExtension(string extension) => CompilerCore.NormalizeSourceExtension(extension);

    public string GetProjectName(string sourcePath) => Path.GetFileNameWithoutExtension(sourcePath);

    public static string GetRootDirectory(BasicCompilerSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        string root = string.IsNullOrWhiteSpace(settings.ProjectRoot) ? NativeLibraryDefaults.DefaultProjectRoot : settings.ProjectRoot.Trim();
        return Path.GetFullPath(root);
    }

    public static string ValidateProjectName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        string trimmed = name.Trim();
        if (trimmed.Length > 64 || trimmed is "." or ".." ||
            trimmed.Any(character => !(char.IsAsciiLetterOrDigit(character) || character is ' ' or '-' or '_' or '.')) ||
            trimmed.EndsWith('.') || trimmed.EndsWith(' '))
            throw new ArgumentException("Use 1-64 letters, numbers, spaces, dots, dashes, or underscores; the name cannot end in a dot or space.", nameof(name));
        string deviceName = trimmed.Split('.')[0];
        if (new[] { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" }
            .Contains(deviceName, StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException("This name is reserved by Windows. Choose another project name.", nameof(name));
        return trimmed;
    }

    public Task<string> CreateProjectAsync(BasicCompilerSettings settings, string projectName, CancellationToken cancellationToken = default) =>
        CreateProjectAsync(settings, projectName, ".bas", new KatjeCompilerProjectConfiguration(), cancellationToken);

    public Task<string> CreateProjectAsync(BasicCompilerSettings settings, string projectName, string extension, CancellationToken cancellationToken = default) =>
        CreateProjectAsync(settings, projectName, extension, new KatjeCompilerProjectConfiguration(), cancellationToken);

    public async Task<string> CreateProjectAsync(BasicCompilerSettings settings, string projectName, string extension,
        KatjeCompilerProjectConfiguration configuration, CancellationToken cancellationToken = default, string? initialSource = null)
    {
        string requestedName = ValidateProjectName(projectName);
        string normalizedExtension = NormalizeSourceExtension(extension);
        string languageDirectory = GetLanguageDirectory(settings, normalizedExtension);
        Directory.CreateDirectory(languageDirectory);
        for (int index = 0; ; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string name = GetIndexedProjectName(requestedName, index);
            string projectDirectory = GetProjectDirectory(settings, name, normalizedExtension);
            string reservationPath = Path.Combine(languageDirectory, $".{name}.creating");
            if (Directory.Exists(projectDirectory)) continue;
            FileStream reservation;
            try { reservation = new FileStream(reservationPath, FileMode.CreateNew, FileAccess.Write, FileShare.None); }
            catch (IOException) when (File.Exists(reservationPath)) { continue; }
            using (reservation)
            {
                try
                {
                    if (Directory.Exists(projectDirectory)) continue;
                    string sourcePath = GetSourcePath(settings, name, normalizedExtension);
                    Directory.CreateDirectory(projectDirectory);
                    Directory.CreateDirectory(Path.GetDirectoryName(sourcePath)!);
                    Directory.CreateDirectory(Path.Combine(projectDirectory, "obj"));
                    EnsurePlatformBinaryDirectories(projectDirectory);
                    Directory.CreateDirectory(Path.Combine(projectDirectory, "backups"));
                    await File.WriteAllTextAsync(sourcePath, initialSource ?? string.Empty, cancellationToken).ConfigureAwait(false);
                    await SaveConfigurationAsync(settings, name, normalizedExtension, configuration, cancellationToken).ConfigureAwait(false);
                    return sourcePath;
                }
                catch (IOException) when (Directory.Exists(projectDirectory) && File.Exists(GetSourcePath(settings, name, normalizedExtension)))
                {
                    continue;
                }
                finally
                {
                    reservation.Dispose();
                    File.Delete(reservationPath);
                }
            }
        }
    }

    public async Task<string> ImportSourceAsync(BasicCompilerSettings settings, string sourcePath, CancellationToken cancellationToken = default)
    {
        string fullSourcePath = Path.GetFullPath(sourcePath);
        string requestedName = ValidateProjectName(Path.GetFileNameWithoutExtension(fullSourcePath));
        string extension = NormalizeSourceExtension(Path.GetExtension(fullSourcePath));
        string languageDirectory = GetLanguageDirectory(settings, extension);
        Directory.CreateDirectory(languageDirectory);
        for (int index = 0; ; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string name = GetIndexedProjectName(requestedName, index);
            string projectDirectory = GetProjectDirectory(settings, name, extension);
            string targetPath = GetSourcePath(settings, name, extension);
            if (string.Equals(fullSourcePath, targetPath, StringComparison.OrdinalIgnoreCase)) return targetPath;
            string reservationPath = Path.Combine(languageDirectory, $".{name}.creating");
            if (Directory.Exists(projectDirectory)) continue;
            FileStream reservation;
            try { reservation = new FileStream(reservationPath, FileMode.CreateNew, FileAccess.Write, FileShare.None); }
            catch (IOException) when (File.Exists(reservationPath)) { continue; }
            using (reservation)
            {
                try
                {
                    if (Directory.Exists(projectDirectory)) continue;
                    Directory.CreateDirectory(projectDirectory);
                    Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
                    Directory.CreateDirectory(Path.Combine(projectDirectory, "obj"));
                    EnsurePlatformBinaryDirectories(projectDirectory);
                    Directory.CreateDirectory(Path.Combine(projectDirectory, "backups"));
                    await using var target = new FileStream(targetPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous);
                    await using var input = new FileStream(fullSourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
                    await input.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
                    return targetPath;
                }
                catch (IOException) when (Directory.Exists(projectDirectory) && File.Exists(targetPath)) { }
                finally
                {
                    reservation.Dispose();
                    File.Delete(reservationPath);
                }
            }
        }
    }

    private static string GetIndexedProjectName(string requestedName, int index)
    {
        if (index == 0) return requestedName;
        string suffix = $"-{index}";
        string baseName = requestedName[..Math.Min(requestedName.Length, 64 - suffix.Length)].TrimEnd('.', ' ');
        return ValidateProjectName(baseName + suffix);
    }

    public Task<IReadOnlyList<ExistingProject>> ListProjectsAsync(BasicCompilerSettings settings, CancellationToken cancellationToken = default) =>
        Task.Run<IReadOnlyList<ExistingProject>>(() =>
        {
            string root = GetRootDirectory(settings);
            if (!Directory.Exists(root)) return [];
            var projects = new List<ExistingProject>();
            HashSet<string> languageFolders = CompilerCore.Languages
                .Select(GetLanguageFolderName)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (string rootChild in Directory.EnumerateDirectories(root))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!languageFolders.Contains(Path.GetFileName(rootChild)))
                {
                    AddProjectsFromDirectory(rootChild);
                    continue;
                }

                foreach (string projectDirectory in Directory.EnumerateDirectories(rootChild))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    AddProjectsFromDirectory(projectDirectory);
                }
            }

            void AddProjectsFromDirectory(string projectDirectory)
            {
                string sourceDirectory = Path.Combine(projectDirectory, "src");
                if (!Directory.Exists(sourceDirectory)) return;
                foreach (string sourcePath in Directory.EnumerateFiles(sourceDirectory))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string extension = Path.GetExtension(sourcePath);
                    if (!CompilerCore.IsSupportedExtension(extension)) continue;
                    if (IsGeneratedCSource(sourcePath)) continue;
                    projects.Add(new ExistingProject(Path.GetFileNameWithoutExtension(sourcePath),
                        CompilerCore.GetLanguage(extension).Name, sourcePath));
                }
            }

            bool IsGeneratedCSource(string sourcePath)
            {
                if (!Path.GetExtension(sourcePath).Equals(".c", StringComparison.OrdinalIgnoreCase)) return false;
                if (sourcePath.EndsWith(".generated.c", StringComparison.OrdinalIgnoreCase)) return true;
                try
                {
                    string source = File.ReadAllText(sourcePath);
                    return source.TrimStart('\uFEFF', ' ', '\t', '\r', '\n')
                        .StartsWith("/* Generated from source file:", StringComparison.Ordinal);
                }
                catch (IOException)
                {
                    return false;
                }
                catch (UnauthorizedAccessException)
                {
                    return false;
                }
            }
            return (IReadOnlyList<ExistingProject>)projects.OrderBy(project => project.Language, StringComparer.OrdinalIgnoreCase)
                .ThenBy(project => project.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        }, cancellationToken);

    public async Task<string> CreateBackupAsync(string sourcePath, string source, CancellationToken cancellationToken = default)
    {
        string projectDirectory = Directory.GetParent(Path.GetDirectoryName(sourcePath)!)?.FullName
            ?? throw new InvalidOperationException("The source file is not inside a project source directory.");
        string projectName = Path.GetFileNameWithoutExtension(sourcePath);
        string backupDirectory = Path.Combine(projectDirectory, "backups");
        Directory.CreateDirectory(backupDirectory);
        string backupPath = Path.Combine(backupDirectory, $"{projectName}-{DateTime.Now:yyyyMMdd-HHmmssfffffff}.bak");
        await File.WriteAllTextAsync(backupPath, source, cancellationToken).ConfigureAwait(false);
        return backupPath;
    }
}
