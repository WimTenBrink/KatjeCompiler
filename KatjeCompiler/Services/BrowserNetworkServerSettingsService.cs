namespace KatjeCompiler.Services;

public sealed class BrowserNetworkServerSettingsService
{
    private static readonly string[] DefaultServers = [
        "192.168.178.120",
        "192.168.178.130",
        "192.168.178.140",
        "katje-fs",
        "foxboom-fs"
    ];

    private readonly string _settingsPath;

    public BrowserNetworkServerSettingsService(string settingsDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsDirectory);
        _settingsPath = Path.Combine(settingsDirectory, "network-servers.json");
    }

    public async Task<IReadOnlyList<string>> GetServersAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_settingsPath))
        {
            await SaveServersAsync(DefaultServers, cancellationToken).ConfigureAwait(false);
            return DefaultServers;
        }

        string json = await File.ReadAllTextAsync(_settingsPath, cancellationToken).ConfigureAwait(false);
        string[] servers = JsonSerializer.Deserialize<string[]>(json)
            ?? throw new JsonException("The configured network server list is empty or invalid.");
        return NormalizeServers(servers);
    }

    public async Task SaveServersAsync(IEnumerable<string> servers, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(servers);
        string[] normalized = NormalizeServers(servers);
        string directory = Path.GetDirectoryName(_settingsPath)
            ?? throw new InvalidOperationException("The network server settings path has no parent directory.");
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(_settingsPath, JsonSerializer.Serialize(normalized, new JsonSerializerOptions { WriteIndented = true }), cancellationToken)
            .ConfigureAwait(false);
    }

    public static string NormalizeServerName(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        string server = value.Trim().Trim('\\', '/');
        bool isIpv4 = System.Net.IPAddress.TryParse(server, out System.Net.IPAddress? address) && address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork;
        if (server.Length == 0 || server.Contains('\\') || server.Contains('/') ||
            (!isIpv4 && Uri.CheckHostName(server) != UriHostNameType.Dns))
            throw new ArgumentException("Enter a DNS server name or IPv4 address, not a share path.", nameof(value));
        return server;
    }

    private static string[] NormalizeServers(IEnumerable<string> servers)
    {
        var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var normalized = new List<string>();
        foreach (string value in servers)
        {
            string server = NormalizeServerName(value);
            if (unique.Add(server)) normalized.Add(server);
        }
        return normalized.ToArray();
    }
}
