namespace KatjeCompiler.Forms;

public sealed class ArduinoConnectedBoardsDocument : Form
{
    private readonly BasicCompilerSettingsService _settings;
    private readonly AiTaskQueueService _tasks;
    private readonly ArduinoProjectWorkspaceService _workspace;
    private readonly Action<Exception, string> _report;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly DataGridView _results = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        MultiSelect = false,
        RowHeadersVisible = false
    };
    private readonly Button _refresh = new() { Text = "Check connected boards", AutoSize = true };
    private readonly ToolStripStatusLabel _status = new("Refresh to check connected USB and serial ports") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };

    public ArduinoConnectedBoardsDocument(BasicCompilerSettingsService settings, AiTaskQueueService tasks,
        string applicationDataDirectory, Action<Exception, string> report)
    {
        _settings = settings;
        _tasks = tasks;
        _workspace = new ArduinoProjectWorkspaceService(applicationDataDirectory);
        _report = report;
        Text = "Connected Arduino Boards";
        Width = 900;
        Height = 500;
        MinimumSize = new Size(650, 350);
        _results.Columns.Add(new DataGridViewTextBoxColumn { Name = "Board", HeaderText = "Detected board", FillWeight = 30 });
        _results.Columns.Add(new DataGridViewTextBoxColumn { Name = "Fqbn", HeaderText = "Board FQBN", FillWeight = 35 });
        _results.Columns.Add(new DataGridViewTextBoxColumn { Name = "Port", HeaderText = "Port", FillWeight = 20 });
        _results.Columns.Add(new DataGridViewTextBoxColumn { Name = "Protocol", HeaderText = "Connection", FillWeight = 15 });
        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6) };
        actions.Controls.Add(_refresh);
        actions.Controls.Add(new Label
        {
            AutoSize = true,
            Padding = new Padding(6, 8, 0, 0),
            Text = "Detection uses Arduino CLI's USB/serial port list. Connect a board and refresh; some adapters may not identify a board model."
        });
        var status = new StatusStrip();
        status.Items.Add(_status);
        Controls.Add(_results);
        Controls.Add(actions);
        Controls.Add(status);
        _refresh.Click += async (_, _) => await RefreshBoardsAsync();
        Shown += async (_, _) => await RefreshBoardsAsync();
        FormClosing += (_, _) => _lifetime.Cancel();
        FormClosed += (_, _) => _lifetime.Dispose();
    }

    private async Task RefreshBoardsAsync()
    {
        _refresh.Enabled = false;
        _status.Text = "Checking connected boards and serial ports...";
        try
        {
            IReadOnlyList<ArduinoPort> ports = await _tasks.Enqueue("Detect connected Arduino boards", async context =>
            {
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string cliPath = _workspace.FindArduinoCli(settings)
                    ?? throw new FileNotFoundException("Arduino CLI was not found. Install it under Libraries\\ArduinoData or check the IDE data folder.");
                return await ArduinoProjectWorkspaceService.ListPortsAsync(cliPath, context.CancellationToken).ConfigureAwait(false);
            }, _lifetime.Token);
            _results.Rows.Clear();
            foreach (ArduinoPort port in ports)
            {
                _results.Rows.Add(
                    string.IsNullOrWhiteSpace(port.BoardName) ? "Unknown board" : port.BoardName,
                    port.BoardFqbn,
                    port.Address,
                    string.IsNullOrWhiteSpace(port.Protocol) ? "Unknown" : port.Protocol);
            }
            _status.Text = ports.Count == 0
                ? "No connected Arduino-compatible boards or serial ports were detected."
                : $"Detected {ports.Count} port/board match(es). A port may appear more than once if multiple board definitions match.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (FileNotFoundException exception)
        {
            _results.Rows.Clear();
            _status.Text = "Arduino CLI is required to detect connected boards.";
            _report(exception, "Detect connected Arduino boards");
        }
        catch (Exception exception)
        {
            _status.Text = "Could not check connected boards.";
            _report(exception, "Detect connected Arduino boards");
        }
        finally
        {
            if (!IsDisposed) _refresh.Enabled = true;
        }
    }
}
