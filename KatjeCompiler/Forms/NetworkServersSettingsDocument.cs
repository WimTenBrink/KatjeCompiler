namespace KatjeCompiler.Forms;

public sealed class NetworkServersSettingsDocument : Form
{
    private readonly BrowserNetworkServerSettingsService _settings;
    private readonly Action<Exception, string> _report;
    private readonly Func<Task> _serversChanged;
    private readonly ListBox _servers = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly TextBox _serverName = new() { Width = 260, AccessibleName = "Server name or IPv4 address" };
    private readonly ToolStripStatusLabel _status = new("Ready") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly CancellationTokenSource _lifetime = new();

    public NetworkServersSettingsDocument(BrowserNetworkServerSettingsService settings, Action<Exception, string> exceptionReporter, Func<Task> serversChanged)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _report = exceptionReporter ?? throw new ArgumentNullException(nameof(exceptionReporter));
        _serversChanged = serversChanged ?? throw new ArgumentNullException(nameof(serversChanged));
        Text = "Network Server Settings";
        Size = new Size(700, 500);
        MinimumSize = new Size(520, 360);

        var entryBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(6) };
        entryBar.Controls.Add(new Label { Text = "Server name or IPv4 address:", AutoSize = true, Margin = new Padding(2, 6, 2, 0) });
        entryBar.Controls.Add(_serverName);
        entryBar.Controls.Add(CreateButton("Add", async (_, _) => await AddServerAsync()));
        entryBar.Controls.Add(CreateButton("Remove selected", (_, _) => RemoveSelectedServer()));
        entryBar.Controls.Add(CreateButton("Save", async (_, _) => await SaveAsync()));

        var status = new StatusStrip();
        status.Items.Add(_status);
        var settingsPage = new TabPage("Servers");
        settingsPage.Controls.Add(_servers);
        settingsPage.Controls.Add(entryBar);
        settingsPage.Controls.Add(status);
        var aboutPage = new TabPage("About");
        aboutPage.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(18),
            Text = "Maintain servers shown in the Folder Browser's editable Server dropdown. The list is stored in the current user's Browser settings under %AppData%\\Katje\\Browser. Entries may be DNS names or IPv4 addresses; full share paths are entered directly in the Folder Browser. Windows network discovery is best-effort and may not list every reachable computer."
        });
        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.AddRange([settingsPage, aboutPage]);
        Controls.Add(tabs);
        Shown += async (_, _) => await LoadAsync();
        FormClosed += (_, _) => { _lifetime.Cancel(); _lifetime.Dispose(); };
    }

    private static Button CreateButton(string label, EventHandler handler)
    {
        var button = new Button { Text = label, AutoSize = true };
        button.Click += handler;
        return button;
    }

    private async Task LoadAsync()
    {
        try
        {
            IReadOnlyList<string> servers = await _settings.GetServersAsync(_lifetime.Token);
            _servers.Items.Clear();
            _servers.Items.AddRange(servers.Cast<object>().ToArray());
            _status.Text = $"{servers.Count:N0} server(s) configured.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException)
        {
            _status.Text = $"Could not load server settings: {exception.Message}";
            _report(exception, "Load network server settings");
        }
    }

    private async Task AddServerAsync()
    {
        try
        {
            string server = BrowserNetworkServerSettingsService.NormalizeServerName(_serverName.Text);
            if (_servers.Items.Cast<string>().Contains(server, StringComparer.OrdinalIgnoreCase))
            {
                _status.Text = $"{server} is already in the list.";
                return;
            }
            _servers.Items.Add(server);
            _serverName.Clear();
            await SaveAsync();
        }
        catch (ArgumentException exception)
        {
            _status.Text = exception.Message;
            _report(exception, "Add network server");
        }
    }

    private void RemoveSelectedServer()
    {
        if (_servers.SelectedIndex < 0)
        {
            _status.Text = "Select a server to remove.";
            return;
        }
        _servers.Items.RemoveAt(_servers.SelectedIndex);
        _ = SaveAsync();
    }

    private async Task SaveAsync()
    {
        try
        {
            string[] servers = _servers.Items.Cast<string>().ToArray();
            await _settings.SaveServersAsync(servers, _lifetime.Token);
            await _serversChanged();
            _status.Text = $"Saved {servers.Length:N0} server(s).";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            _status.Text = $"Could not save server settings: {exception.Message}";
            _report(exception, "Save network server settings");
        }
    }
}
