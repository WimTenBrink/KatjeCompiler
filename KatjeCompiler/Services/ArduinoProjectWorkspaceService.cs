namespace KatjeCompiler.Services;

public sealed record ArduinoProjectConfiguration(string BoardFqbn, string BoardName);
public sealed record ArduinoBoard(string Fqbn, string Name)
{
    public string DisplayName => $"{Name} ({Fqbn})";
}
public sealed record ArduinoPort(string Address, string Protocol, string BoardName, string BoardFqbn)
{
    public string DisplayName => string.IsNullOrWhiteSpace(BoardName)
        ? $"{Address} ({Protocol})"
        : $"{Address} — {BoardName} ({BoardFqbn})";
}

public sealed class ArduinoProjectWorkspaceService(string applicationDataDirectory)
{
    private const string ConfigurationFileName = "arduino-project.json";
    private readonly string _applicationDataDirectory = Path.GetFullPath(applicationDataDirectory);

    public static string GetArduinoDirectory(BasicCompilerSettings settings) =>
        Path.Combine(BasicProjectWorkspaceService.GetRootDirectory(settings), "Arduino");

    public static string GetConfigurationPath(string projectDirectory) => Path.Combine(projectDirectory, ConfigurationFileName);

    public static bool TryFindProjectDirectory(string sourcePath, out string projectDirectory)
    {
        string fullPath = Path.GetFullPath(sourcePath);
        string? sourceDirectory = Path.GetDirectoryName(fullPath);
        if (sourceDirectory is not null && Path.GetFileName(sourceDirectory).Equals("src", StringComparison.OrdinalIgnoreCase))
        {
            string? candidate = Directory.GetParent(sourceDirectory)?.FullName;
            if (candidate is not null && Directory.GetParent(candidate)?.Name.Equals("Arduino", StringComparison.OrdinalIgnoreCase) == true)
            {
                projectDirectory = candidate;
                return true;
            }
        }
        projectDirectory = string.Empty;
        return false;
    }

    public async Task<string> CreateProjectAsync(BasicCompilerSettings settings, string projectName, string boardFqbn,
        string boardName, CancellationToken cancellationToken = default, IReadOnlyDictionary<string, string>? sourceFiles = null)
    {
        string name = BasicProjectWorkspaceService.ValidateProjectName(projectName);
        ValidateFqbn(boardFqbn);
        string rootDirectory = GetArduinoDirectory(settings);
        string projectDirectory = Path.Combine(rootDirectory, name);
        Directory.CreateDirectory(rootDirectory);
        if (Directory.Exists(projectDirectory))
            throw new IOException($"An Arduino project named '{name}' already exists.");

        string stagingDirectory = Path.Combine(rootDirectory, $".{name}.{Guid.NewGuid():N}.creating");
        Directory.CreateDirectory(stagingDirectory);
        try
        {
            Directory.CreateDirectory(Path.Combine(stagingDirectory, "src"));
            Directory.CreateDirectory(Path.Combine(stagingDirectory, "obj"));
            Directory.CreateDirectory(Path.Combine(stagingDirectory, "bin"));
            Directory.CreateDirectory(Path.Combine(stagingDirectory, "backups"));
            var configuration = new ArduinoProjectConfiguration(boardFqbn.Trim(), string.IsNullOrWhiteSpace(boardName) ? boardFqbn.Trim() : boardName.Trim());
            await SaveConfigurationAsync(stagingDirectory, configuration, cancellationToken).ConfigureAwait(false);
            IReadOnlyDictionary<string, string> files = sourceFiles ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["setup.c"] = "void setup()\n{\n    // Initialize the board here.\n}\n",
                ["main.c"] = "void loop()\n{\n    // Add the main board logic here.\n}\n"
            };
            if (!files.Keys.Any(fileName => fileName.Equals("setup.c", StringComparison.OrdinalIgnoreCase)) ||
                !files.Keys.Any(fileName => fileName.Equals("main.c", StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("An Arduino project must include setup.c and main.c sections.", nameof(sourceFiles));
            foreach ((string fileName, string source) in files)
            {
                string normalizedName = Path.GetFileName(fileName);
                if (!normalizedName.Equals(fileName, StringComparison.Ordinal) || !Path.GetExtension(fileName).Equals(".c", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException($"Arduino source section name '{fileName}' must be a C filename without a directory.", nameof(sourceFiles));
                await File.WriteAllTextAsync(Path.Combine(stagingDirectory, "src", normalizedName), source, cancellationToken).ConfigureAwait(false);
            }
            cancellationToken.ThrowIfCancellationRequested();
            Directory.Move(stagingDirectory, projectDirectory);
            return projectDirectory;
        }
        catch
        {
            if (Directory.Exists(stagingDirectory)) Directory.Delete(stagingDirectory, recursive: true);
            throw;
        }
    }

    public static async Task<ArduinoProjectConfiguration> LoadConfigurationAsync(string projectDirectory,
        CancellationToken cancellationToken = default)
    {
        string path = GetConfigurationPath(projectDirectory);
        if (!File.Exists(path)) throw new FileNotFoundException("Arduino project configuration was not found.", path);
        string json = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        ArduinoProjectConfiguration configuration = JsonSerializer.Deserialize<ArduinoProjectConfiguration>(json)
            ?? throw new JsonException($"Arduino project configuration is empty or invalid: {path}");
        ValidateFqbn(configuration.BoardFqbn);
        return configuration;
    }

    public static async Task SaveConfigurationAsync(string projectDirectory, ArduinoProjectConfiguration configuration,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ValidateFqbn(configuration.BoardFqbn);
        Directory.CreateDirectory(projectDirectory);
        string json = JsonSerializer.Serialize(configuration, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(GetConfigurationPath(projectDirectory), json, cancellationToken).ConfigureAwait(false);
    }

    public static async Task<IReadOnlyList<string>> ListSourceFilesAsync(string projectDirectory,
        CancellationToken cancellationToken = default)
    {
        string sourceDirectory = Path.Combine(projectDirectory, "src");
        if (!Directory.Exists(sourceDirectory)) return [];
        return await Task.Run<IReadOnlyList<string>>(() => Directory.EnumerateFiles(sourceDirectory, "*.c", SearchOption.TopDirectoryOnly)
            .OrderBy(path => Path.GetFileName(path).Equals("setup.c", StringComparison.OrdinalIgnoreCase) ? 0 :
                Path.GetFileName(path).Equals("main.c", StringComparison.OrdinalIgnoreCase) ? 1 : 2)
            .ThenBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase).ToArray(), cancellationToken).ConfigureAwait(false);
    }

    public string? FindArduinoCli(BasicCompilerSettings settings)
    {
        string projectRoot = BasicProjectWorkspaceService.GetRootDirectory(settings);
        string[] roots =
        [
            Path.Combine(_applicationDataDirectory, "Libraries", "ArduinoData"),
            Path.Combine(AppContext.BaseDirectory, "Libraries", "ArduinoData"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Libraries", "ArduinoData")),
            Path.Combine(projectRoot, "Libraries", "ArduinoData"),
            Path.Combine(projectRoot, "ArduinoData")
        ];
        string[] names = OperatingSystem.IsWindows() ? ["arduino-cli.exe", "arduino-cli"] : ["arduino-cli"];
        foreach (string root in roots)
        {
            foreach (string name in names)
            {
                string direct = Path.Combine(root, name);
                if (File.Exists(direct)) return direct;
                string bin = Path.Combine(root, "bin", name);
                if (File.Exists(bin)) return bin;
            }
        }
        return null;
    }

    public static async Task<IReadOnlyList<ArduinoBoard>> ListBoardsAsync(string cliPath, CancellationToken cancellationToken)
    {
        ArduinoCliResult result = await RunCliAsync(cliPath, ["board", "listall", "--format", "json"], cancellationToken).ConfigureAwait(false);
        EnsureSuccess(result, "List Arduino boards");
        using JsonDocument document = JsonDocument.Parse(result.StandardOutput);
        var boards = new List<ArduinoBoard>();
        foreach (JsonElement element in EnumerateObjects(document.RootElement))
        {
            string? fqbn = GetString(element, "fqbn");
            string? name = GetString(element, "name");
            if (!string.IsNullOrWhiteSpace(fqbn) && !string.IsNullOrWhiteSpace(name)) boards.Add(new ArduinoBoard(fqbn, name));
        }
        return boards.DistinctBy(board => board.Fqbn, StringComparer.OrdinalIgnoreCase)
            .OrderBy(board => board.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static async Task<IReadOnlyList<ArduinoPort>> ListPortsAsync(string cliPath, CancellationToken cancellationToken)
    {
        ArduinoCliResult result = await RunCliAsync(cliPath, ["board", "list", "--format", "json"], cancellationToken).ConfigureAwait(false);
        EnsureSuccess(result, "Detect connected Arduino boards");
        using JsonDocument document = JsonDocument.Parse(result.StandardOutput);
        var ports = new List<ArduinoPort>();
        foreach (JsonElement detected in GetArrayElements(document.RootElement, "detected_ports"))
        {
            JsonElement portDetails = TryGetProperty(detected, "port", out JsonElement nestedPort) ? nestedPort : detected;
            string? address = GetString(portDetails, "address") ?? GetString(detected, "address");
            if (string.IsNullOrWhiteSpace(address)) continue;
            string protocol = GetString(portDetails, "protocol") ?? GetString(portDetails, "protocol_label") ??
                GetString(detected, "protocol") ?? string.Empty;
            IEnumerable<JsonElement> matchingBoards = GetArrayElements(detected, "matching_boards");
            if (!matchingBoards.Any()) matchingBoards = GetArrayElements(detected, "matchingBoards");
            foreach (JsonElement matching in matchingBoards)
                ports.Add(new ArduinoPort(address, protocol, GetString(matching, "name") ?? string.Empty,
                    GetString(matching, "fqbn") ?? string.Empty));
            if (!ports.Any(port => string.Equals(port.Address, address, StringComparison.OrdinalIgnoreCase)))
                ports.Add(new ArduinoPort(address, protocol, string.Empty, string.Empty));
        }
        return ports.DistinctBy(port => (port.Address, port.BoardFqbn)).ToArray();
    }

    public static async Task<ArduinoCliResult> CompileAsync(string cliPath, string fqbn, string sketchDirectory,
        string outputDirectory, string buildDirectory, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(outputDirectory);
        Directory.CreateDirectory(buildDirectory);
        ArduinoCliResult result = await RunCliAsync(cliPath,
            ["compile", "--fqbn", fqbn, "--output-dir", outputDirectory, "--build-path", buildDirectory, sketchDirectory], cancellationToken).ConfigureAwait(false);
        EnsureSuccess(result, "Compile Arduino project");
        return result;
    }

    public static async Task<ArduinoCliResult> UploadAsync(string cliPath, string fqbn, string port,
        string sketchDirectory, CancellationToken cancellationToken)
    {
        ArduinoCliResult result = await RunCliAsync(cliPath,
            ["upload", "--fqbn", fqbn, "--port", port, sketchDirectory], cancellationToken).ConfigureAwait(false);
        EnsureSuccess(result, "Upload Arduino project");
        return result;
    }

    public static async Task<ArduinoCliResult> InstallCoreAsync(string cliPath, string packageId, CancellationToken cancellationToken)
    {
        ValidatePackageId(packageId);
        ArduinoCliResult index = await RunCliAsync(cliPath, ["core", "update-index"], cancellationToken).ConfigureAwait(false);
        EnsureSuccess(index, "Update Arduino board package index");
        ArduinoCliResult result = await RunCliAsync(cliPath, ["core", "install", packageId], cancellationToken).ConfigureAwait(false);
        EnsureSuccess(result, "Install Arduino board package");
        return result;
    }

    public static async Task<ArduinoCliResult> InstallLibraryAsync(string cliPath, string libraryName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(libraryName);
        ArduinoCliResult result = await RunCliAsync(cliPath, ["lib", "install", libraryName.Trim()], cancellationToken).ConfigureAwait(false);
        EnsureSuccess(result, "Install Arduino library");
        return result;
    }

    public static async Task MonitorPortAsync(string cliPath, string port, int baudRate, Action<string> receive,
        ChannelReader<string> outgoing, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(port);
        ArgumentNullException.ThrowIfNull(outgoing);
        if (baudRate is < 300 or > 2_000_000) throw new ArgumentOutOfRangeException(nameof(baudRate));
        var startInfo = CreateStartInfo(cliPath, ["monitor", "--port", port, "--config", $"baudrate={baudRate}"]);
        startInfo.RedirectStandardInput = true;
        using var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        if (!process.Start()) throw new InvalidOperationException("Arduino CLI serial monitor could not be started.");
        using var monitorCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        CancellationToken monitorToken = monitorCancellation.Token;
        Task stdout = ReadLinesAsync(process.StandardOutput, receive, monitorToken);
        Task stderr = ReadLinesAsync(process.StandardError, receive, monitorToken);
        Task input = WriteLinesAsync(process.StandardInput, outgoing, monitorToken);
        using CancellationTokenRegistration registration = cancellationToken.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
        });
        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            monitorCancellation.Cancel();
            try { await Task.WhenAll(stdout, stderr, input).ConfigureAwait(false); }
            catch (OperationCanceledException) when (monitorToken.IsCancellationRequested) { }
            catch (IOException) when (monitorToken.IsCancellationRequested || process.HasExited) { }
            if (process.ExitCode != 0 && !cancellationToken.IsCancellationRequested)
                throw new InvalidOperationException($"Arduino CLI serial monitor exited with code {process.ExitCode}.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            monitorCancellation.Cancel();
            try { await Task.WhenAll(stdout, stderr, input).ConfigureAwait(false); }
            catch (OperationCanceledException) when (monitorToken.IsCancellationRequested) { }
            catch (IOException) when (monitorToken.IsCancellationRequested || process.HasExited) { }
        }
    }

    private static async Task ReadLinesAsync(StreamReader reader, Action<string> receive, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            string? line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (line is null) return;
            receive(line);
        }
    }

    private static async Task WriteLinesAsync(StreamWriter writer, ChannelReader<string> outgoing, CancellationToken cancellationToken)
    {
        await foreach (string text in outgoing.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            await writer.WriteLineAsync(text.AsMemory(), cancellationToken).ConfigureAwait(false);
            await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<ArduinoCliResult> RunCliAsync(string cliPath, IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        var process = new Process { StartInfo = CreateStartInfo(cliPath, arguments) };
        using (process)
        {
            if (!process.Start()) throw new InvalidOperationException("Arduino CLI could not be started.");
            Task<string> stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
            Task<string> stderr = process.StandardError.ReadToEndAsync(cancellationToken);
            try { await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException)
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
                throw;
            }
            return new ArduinoCliResult(process.ExitCode, await stdout.ConfigureAwait(false), await stderr.ConfigureAwait(false));
        }
    }

    private static ProcessStartInfo CreateStartInfo(string cliPath, IReadOnlyList<string> arguments)
    {
        var startInfo = new ProcessStartInfo(cliPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        string? executableDirectory = Path.GetDirectoryName(Path.GetFullPath(cliPath));
        string? parentDirectory = executableDirectory is null ? null : Directory.GetParent(executableDirectory)?.FullName;
        string? configPath = new[] { executableDirectory, parentDirectory }
            .Where(directory => directory is not null)
            .SelectMany(directory => new[] { "arduino-cli.yaml", "arduino-cli.yml" }
                .Select(fileName => Path.Combine(directory!, fileName)))
            .FirstOrDefault(File.Exists);
        if (configPath is not null)
        {
            startInfo.ArgumentList.Add("--config-file");
            startInfo.ArgumentList.Add(configPath);
        }
        foreach (string argument in arguments) startInfo.ArgumentList.Add(argument);
        return startInfo;
    }

    private static IEnumerable<JsonElement> EnumerateObjects(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            yield return element;
            foreach (JsonProperty property in element.EnumerateObject())
                foreach (JsonElement nested in EnumerateObjects(property.Value)) yield return nested;
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (JsonElement item in element.EnumerateArray())
                foreach (JsonElement nested in EnumerateObjects(item)) yield return nested;
    }

    private static IEnumerable<JsonElement> GetArrayElements(JsonElement element, string propertyName)
    {
        if (TryGetProperty(element, propertyName, out JsonElement value) && value.ValueKind == JsonValueKind.Array)
            return value.EnumerateArray().ToArray();
        return [];
    }

    private static string? GetString(JsonElement element, string propertyName) =>
        TryGetProperty(element, propertyName, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool TryGetProperty(JsonElement element, string propertyName, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in element.EnumerateObject())
                if (property.Name.Equals(propertyName, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
        }
        value = default;
        return false;
    }

    private static void EnsureSuccess(ArduinoCliResult result, string action)
    {
        if (result.ExitCode != 0)
            throw new InvalidOperationException($"{action} failed (exit code {result.ExitCode}).\r\n{result.StandardError}\r\n{result.StandardOutput}".Trim());
    }

    private static void ValidateFqbn(string fqbn)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fqbn);
        if (fqbn.Length > 256 || fqbn.Any(char.IsWhiteSpace) || fqbn.Split(':').Length < 3 || fqbn.Any(char.IsControl))
            throw new ArgumentException("Enter a valid Arduino FQBN such as 'rp2040:rp2040:rpipico'.", nameof(fqbn));
    }

    private static void ValidatePackageId(string packageId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageId);
        if (packageId.Length > 128 || packageId.Any(character => !(char.IsAsciiLetterOrDigit(character) || character is ':' or '_' or '-' or '.')))
            throw new ArgumentException("The board package ID contains unsupported characters.", nameof(packageId));
    }
}

public sealed record ArduinoCliResult(int ExitCode, string StandardOutput, string StandardError)
{
    public string CombinedOutput => string.Join(Environment.NewLine, new[] { StandardOutput, StandardError }.Where(text => !string.IsNullOrWhiteSpace(text)));
}
