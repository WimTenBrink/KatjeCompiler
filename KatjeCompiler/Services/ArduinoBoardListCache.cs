namespace KatjeCompiler.Services;

public sealed class ArduinoBoardListCache
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _sync = new();
    private string? _cliPath;
    private IReadOnlyList<ArduinoBoard>? _installedBoards;
    private long _generation;

    public async Task<IReadOnlyList<ArduinoBoard>> LoadInstalledBoardsAsync(string cliPath, bool refresh,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cliPath);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            long generation;
            lock (_sync)
            {
                if (!refresh && _installedBoards is not null && PathsEqual(_cliPath, cliPath)) return _installedBoards;
                generation = _generation;
            }
            IReadOnlyList<ArduinoBoard> boards = await ArduinoProjectWorkspaceService.ListBoardsAsync(cliPath, cancellationToken).ConfigureAwait(false);
            lock (_sync)
            {
                if (generation == _generation)
                {
                    _cliPath = Path.GetFullPath(cliPath);
                    _installedBoards = boards;
                    Log.Information("Cached {BoardCount} Arduino board definitions from {ArduinoCliPath}", boards.Count, _cliPath);
                }
            }
            return boards;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Invalidate()
    {
        lock (_sync)
        {
            _generation++;
            _installedBoards = null;
            _cliPath = null;
        }
    }

    public static IReadOnlyList<ArduinoBoard> Combine(IReadOnlyList<ArduinoBoard> installedBoards,
        IReadOnlyList<ArduinoManagedBoard> managedBoards, ArduinoBoard? projectBoard = null)
    {
        return installedBoards
            .Concat(managedBoards.Select(board => new ArduinoBoard(board.Fqbn, board.Name)))
            .Concat(projectBoard is null ? [] : [projectBoard])
            .GroupBy(board => board.Fqbn, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .OrderBy(board => board.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(board => board.Fqbn, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static bool PathsEqual(string? left, string right) => left is not null &&
        string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal);
}
