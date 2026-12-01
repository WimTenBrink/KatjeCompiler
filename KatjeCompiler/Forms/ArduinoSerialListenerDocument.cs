namespace KatjeCompiler.Forms;

public sealed class ArduinoSerialListenerDocument : Form
{
    private readonly BasicCompilerSettingsService _settings;
    private readonly AiTaskQueueService _tasks;
    private readonly ArduinoProjectWorkspaceService _workspace;
    private readonly Action<Exception, string> _report;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly ComboBox _ports = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 440, DisplayMember = nameof(ArduinoPort.DisplayName) };
    private readonly ComboBox _baud = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly TextBox _send = new() { Width = 300, PlaceholderText = "Optional text to send" };
    private readonly RichTextBox _log = new() { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = true, Font = new Font("Consolas", 9F) };
    private readonly Button _start = new() { Text = "Start listener", AutoSize = true };
    private readonly Button _stop = new() { Text = "Stop", AutoSize = true, Enabled = false };
    private readonly ToolStripStatusLabel _status = new("Detect a port, choose a baud rate, then start listening") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private Channel<string>? _outgoing;
    private CancellationTokenSource? _monitorCancellation;

    public ArduinoSerialListenerDocument(BasicCompilerSettingsService settings, AiTaskQueueService tasks,
        string applicationDataDirectory, Action<Exception, string> report)
    {
        _settings = settings;
        _tasks = tasks;
        _workspace = new ArduinoProjectWorkspaceService(applicationDataDirectory);
        _report = report;
        Text = "Arduino Serial Port Listener";
        Width = 900;
        Height = 600;
        MinimumSize = new Size(650, 400);
        _baud.Items.AddRange(["9600", "19200", "38400", "57600", "115200", "230400"]);
        _baud.SelectedItem = "115200";
        var controls = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(6) };
        controls.Controls.Add(new Label { Text = "Port:", AutoSize = true, Padding = new Padding(0, 7, 0, 0) });
        controls.Controls.Add(_ports);
        var detect = new Button { Text = "Detect ports", AutoSize = true };
        detect.Click += async (_, _) => await RefreshPortsAsync();
        controls.Controls.Add(detect);
        controls.Controls.Add(new Label { Text = "Baud:", AutoSize = true, Padding = new Padding(0, 7, 0, 0) });
        controls.Controls.Add(_baud);
        _start.Click += async (_, _) => await StartListenerAsync();
        controls.Controls.Add(_start);
        _stop.Click += (_, _) => StopListener();
        controls.Controls.Add(_stop);
        controls.Controls.Add(_send);
        var send = new Button { Text = "Send", AutoSize = true };
        send.Click += (_, _) => SendText();
        controls.Controls.Add(send);
        var status = new StatusStrip();
        status.Items.Add(_status);
        Controls.Add(_log);
        Controls.Add(controls);
        Controls.Add(status);
        Shown += async (_, _) => await RefreshPortsAsync();
        FormClosing += (_, _) => { StopListener(); _lifetime.Cancel(); };
        FormClosed += (_, _) => _lifetime.Dispose();
    }

    private async Task RefreshPortsAsync()
    {
        string? selectedAddress = (_ports.SelectedItem as ArduinoPort)?.Address;
        _status.Text = "Detecting serial ports through Arduino CLI...";
        try
        {
            IReadOnlyList<ArduinoPort> ports = await _tasks.Enqueue("Detect serial ports for listener", async context =>
            {
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string cliPath = _workspace.FindArduinoCli(settings)
                    ?? throw new FileNotFoundException("Arduino CLI was not found. Expected C:\\KatjeCompiler\\Libraries\\ArduinoData\\arduino-cli.exe.");
                IReadOnlyList<ArduinoPort> detected = await ArduinoProjectWorkspaceService.ListPortsAsync(cliPath, context.CancellationToken).ConfigureAwait(false);
                return detected.GroupBy(port => port.Address, StringComparer.OrdinalIgnoreCase)
                    .Select(group => group.FirstOrDefault(port => !string.IsNullOrWhiteSpace(port.BoardName)) ?? group.First())
                    .OrderBy(port => port.Address, StringComparer.OrdinalIgnoreCase).ToArray();
            }, _lifetime.Token);
            _ports.BeginUpdate();
            _ports.Items.Clear();
            _ports.Items.AddRange(ports.Cast<object>().ToArray());
            _ports.EndUpdate();
            if (selectedAddress is not null)
                _ports.SelectedItem = ports.FirstOrDefault(port => port.Address.Equals(selectedAddress, StringComparison.OrdinalIgnoreCase));
            if (_ports.SelectedIndex < 0 && ports.Count > 0) _ports.SelectedIndex = 0;
            _status.Text = ports.Count == 0 ? "No serial ports detected. Connect a board and try again." : $"Found {ports.Count} serial port(s). This listener runs independently of other listener windows.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception)
        {
            _status.Text = "Could not detect serial ports.";
            _report(exception, "Detect serial ports for listener");
        }
    }

    private async Task StartListenerAsync()
    {
        if (_monitorCancellation is not null) return;
        if (_ports.SelectedItem is not ArduinoPort port) { _status.Text = "Select a serial port first."; return; }
        if (!int.TryParse(_baud.SelectedItem as string, NumberStyles.None, CultureInfo.InvariantCulture, out int baudRate))
        { _status.Text = "Select a valid baud rate."; return; }

        var outgoing = Channel.CreateUnbounded<string>();
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _outgoing = outgoing;
        _monitorCancellation = cancellation;
        _start.Enabled = false;
        _stop.Enabled = true;
        _ports.Enabled = false;
        _status.Text = $"Listening on {port.Address} at {baudRate} baud...";
        AppendLog($"[{DateTime.Now:HH:mm:ss.fff}] Listening on {port.Address} ({baudRate} baud)");
        try
        {
            await _tasks.Enqueue($"Serial listener {port.Address}", async context =>
            {
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string cliPath = _workspace.FindArduinoCli(settings)
                    ?? throw new FileNotFoundException("Arduino CLI was not found. Expected C:\\KatjeCompiler\\Libraries\\ArduinoData\\arduino-cli.exe.");
                await ArduinoProjectWorkspaceService.MonitorPortAsync(cliPath, port.Address, baudRate,
                    line => AppendLog($"RX {DateTime.Now:HH:mm:ss.fff} {line}"), outgoing.Reader, context.CancellationToken).ConfigureAwait(false);
                return true;
            }, cancellation.Token);
            _status.Text = $"Listener stopped on {port.Address}.";
        }
        catch (OperationCanceledException) { _status.Text = $"Listener stopped on {port.Address}."; }
        catch (Exception exception)
        {
            _status.Text = $"Listener failed on {port.Address}.";
            _report(exception, $"Serial listener {port.Address}");
        }
        finally
        {
            if (ReferenceEquals(_monitorCancellation, cancellation))
            {
                outgoing.Writer.TryComplete();
                _outgoing = null;
                _monitorCancellation = null;
                cancellation.Dispose();
                if (!IsDisposed)
                {
                    _start.Enabled = true;
                    _stop.Enabled = false;
                    _ports.Enabled = true;
                }
            }
        }
    }

    private void StopListener()
    {
        if (_monitorCancellation is null) return;
        _outgoing?.Writer.TryComplete();
        _outgoing = null;
        _monitorCancellation.Cancel();
    }

    private void SendText()
    {
        string text = _send.Text;
        if (string.IsNullOrEmpty(text)) return;
        if (_monitorCancellation is null || _outgoing is null || !_outgoing.Writer.TryWrite(text))
        { _status.Text = "Start the listener before sending text."; return; }
        AppendLog($"TX {DateTime.Now:HH:mm:ss.fff} {text}");
        _send.Clear();
    }

    private void AppendLog(string message)
    {
        if (IsDisposed || Disposing) return;
        if (_log.InvokeRequired)
        {
            try { _log.BeginInvoke(() => AppendLog(message)); }
            catch (InvalidOperationException) when (IsDisposed || Disposing) { }
            return;
        }
        _log.AppendText(message + Environment.NewLine);
        _log.SelectionStart = _log.TextLength;
        _log.ScrollToCaret();
    }
}
