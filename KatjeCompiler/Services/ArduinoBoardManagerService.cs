namespace KatjeCompiler.Services;

public sealed record ArduinoManagedBoard(string Name, string Fqbn, string Category)
{
    public string DisplayName => $"{Name} ({Fqbn})";
}

public sealed class ArduinoBoardManagerService
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> CatalogGates = new(
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    public static IReadOnlyList<string> Categories { get; } =
    [
        "Development Boards",
        "Wi-Fi and Network Boards",
        "Simple ICs and Microcontrollers",
        "Other Boards"
    ];

    private readonly string _catalogPath;
    private readonly SemaphoreSlim _gate;

    public ArduinoBoardManagerService(string settingsDirectory)
    {
        _catalogPath = Path.Combine(Path.GetFullPath(settingsDirectory), "Arduino", "board-catalog.json");
        _gate = CatalogGates.GetOrAdd(_catalogPath, static _ => new SemaphoreSlim(1, 1));
    }

    public async Task<IReadOnlyList<ArduinoManagedBoard>> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try { return await LoadCoreAsync(cancellationToken).ConfigureAwait(false); }
        finally { _gate.Release(); }
    }

    public async Task<IReadOnlyList<ArduinoManagedBoard>> AddAsync(ArduinoManagedBoard board, CancellationToken cancellationToken = default)
    {
        ValidateBoard(board);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            IReadOnlyList<ArduinoManagedBoard> existing = await LoadCoreAsync(cancellationToken).ConfigureAwait(false);
            if (existing.Any(item => item.Fqbn.Equals(board.Fqbn, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException($"The board FQBN '{board.Fqbn}' is already in the application board catalog.");
            ArduinoManagedBoard[] updated = existing.Append(board with { Name = board.Name.Trim(), Fqbn = board.Fqbn.Trim(), Category = board.Category.Trim() })
                .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray();
            await SaveAsync(updated, cancellationToken).ConfigureAwait(false);
            return updated;
        }
        finally { _gate.Release(); }
    }

    public async Task<IReadOnlyList<ArduinoManagedBoard>> RemoveAsync(string fqbn, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fqbn);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            IReadOnlyList<ArduinoManagedBoard> existing = await LoadCoreAsync(cancellationToken).ConfigureAwait(false);
            ArduinoManagedBoard[] updated = existing.Where(board => !board.Fqbn.Equals(fqbn, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (updated.Length == existing.Count)
                throw new KeyNotFoundException($"The board '{fqbn}' was not found in the application board catalog.");
            await SaveAsync(updated, cancellationToken).ConfigureAwait(false);
            return updated;
        }
        finally { _gate.Release(); }
    }

    private async Task<IReadOnlyList<ArduinoManagedBoard>> LoadCoreAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_catalogPath))
        {
            IReadOnlyList<ArduinoManagedBoard> defaults = CreateDefaults();
            await SaveAsync(defaults, cancellationToken).ConfigureAwait(false);
            return defaults;
        }

        string json = await File.ReadAllTextAsync(_catalogPath, cancellationToken).ConfigureAwait(false);
        ArduinoManagedBoard[] boards = JsonSerializer.Deserialize<ArduinoManagedBoard[]>(json)
            ?? throw new JsonException($"The Arduino board catalog is empty or invalid: {_catalogPath}");
        ArduinoManagedBoard[] migratedBoards = boards.Select(board =>
            string.Equals(board.Fqbn, ArduinoProjectWorkspaceService.LegacyEsp01Fqbn, StringComparison.OrdinalIgnoreCase)
                ? board with { Fqbn = ArduinoProjectWorkspaceService.Esp01Fqbn, Name = "ESP-01 (Generic ESP8266 Module, 1 MB flash)" }
                : board).ToArray();
        ValidateCatalog(migratedBoards);
        if (!boards.SequenceEqual(migratedBoards))
            await SaveAsync(migratedBoards, cancellationToken).ConfigureAwait(false);
        return migratedBoards.OrderBy(board => board.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private async Task SaveAsync(IReadOnlyList<ArduinoManagedBoard> boards, CancellationToken cancellationToken)
    {
        ValidateCatalog(boards);
        string directory = Path.GetDirectoryName(_catalogPath)
            ?? throw new InvalidOperationException("The Arduino board catalog path has no parent directory.");
        Directory.CreateDirectory(directory);
        string temporaryPath = _catalogPath + $".{Guid.NewGuid():N}.tmp";
        string json = JsonSerializer.Serialize(boards, new JsonSerializerOptions { WriteIndented = true });
        try
        {
            await File.WriteAllTextAsync(temporaryPath, json, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, _catalogPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    private static void ValidateCatalog(IEnumerable<ArduinoManagedBoard> boards)
    {
        var fqbnSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ArduinoManagedBoard board in boards)
        {
            ValidateBoard(board);
            if (!fqbnSet.Add(board.Fqbn))
                throw new JsonException($"The Arduino board catalog contains a duplicate FQBN: {board.Fqbn}");
        }
    }

    private static void ValidateBoard(ArduinoManagedBoard board)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentException.ThrowIfNullOrWhiteSpace(board.Name);
        ArgumentException.ThrowIfNullOrWhiteSpace(board.Fqbn);
        if (board.Name.Trim().Length > 120)
            throw new ArgumentException("Board names must not exceed 120 characters.", nameof(board));
        if (board.Category is null || !Categories.Contains(board.Category.Trim(), StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a category from the application board manager.", nameof(board));
        if (board.Fqbn.Length > 256 || board.Fqbn.Any(char.IsWhiteSpace) || board.Fqbn.Split(':').Length < 3 || board.Fqbn.Any(char.IsControl))
            throw new ArgumentException("Enter a valid Arduino FQBN, for example 'rp2040:rp2040:rpipico'.", nameof(board));
    }

    private static IReadOnlyList<ArduinoManagedBoard> CreateDefaults() =>
    [
        new("Raspberry Pi Pico", "rp2040:rp2040:rpipico", "Development Boards"),
        new("Raspberry Pi Pico W", "rp2040:rp2040:rpipicow", "Wi-Fi and Network Boards"),
        new("ESP-01 (Generic ESP8266 Module, 1 MB flash)", ArduinoProjectWorkspaceService.Esp01Fqbn, "Wi-Fi and Network Boards"),
        new("NodeMCU ESP8266", "esp8266:esp8266:nodemcuv2", "Wi-Fi and Network Boards"),
        new("ATtiny85 (ATTinyCore)", "ATTinyCore:avr:attinyx5", "Simple ICs and Microcontrollers")
    ];
}
