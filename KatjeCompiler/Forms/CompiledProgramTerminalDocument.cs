namespace KatjeCompiler.Forms;

public sealed class CompiledProgramTerminalDocument : Form
{
    private readonly AiTaskQueueService _tasks;
    private readonly Func<CancellationToken, Task<ProcessStartInfo>> _startInfoFactory;
    private readonly Action<Exception, string> _report;
    private readonly string _taskName;
    private IDisposable? _runReservation;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Channel<string> _input = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
    private readonly RichTextBox _terminal = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        WordWrap = true,
        BackColor = Color.FromArgb(12, 16, 22),
        ForeColor = Color.FromArgb(218, 234, 239),
        Font = new Font("Consolas", 11F),
        BorderStyle = BorderStyle.None,
        DetectUrls = false
    };
    private readonly ToolStripButton _stopButton = new("Stop") { Enabled = false };
    private readonly Label _completionBanner = new()
    {
        Dock = DockStyle.Bottom,
        Height = 34,
        Visible = false,
        Padding = new Padding(12, 0, 0, 0),
        TextAlign = ContentAlignment.MiddleLeft,
        BackColor = Color.FromArgb(225, 238, 230),
        ForeColor = Color.FromArgb(35, 90, 55)
    };
    private int _inputStart = -1;
    private readonly ToolStripStatusLabel _status = new("Waiting to start...") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private bool _finished;

    public CompiledProgramTerminalDocument(string title, string taskName, AiTaskQueueService tasks,
        Func<CancellationToken, Task<ProcessStartInfo>> startInfoFactory, Action<Exception, string> report, IDisposable runReservation)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(taskName);
        ArgumentNullException.ThrowIfNull(tasks);
        ArgumentNullException.ThrowIfNull(startInfoFactory);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(runReservation);
        _tasks = tasks;
        _taskName = taskName;
        _startInfoFactory = startInfoFactory;
        _report = report;
        _runReservation = runReservation;
        Text = $"Terminal — {title}";
        Width = 900;
        Height = 560;
        MinimumSize = new Size(600, 360);
        KeyPreview = true;

        var commands = new ToolStrip { Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden };
        _stopButton.Click += (_, _) => _stop.Cancel();
        commands.Items.Add(_stopButton);
        commands.Items.Add(new ToolStripButton("Clear", null, (_, _) => ClearTerminal()) { ToolTipText = "Clear the displayed terminal output" });
        _terminal.KeyDown += (_, args) => HandleTerminalKeyDown(args);
        _terminal.KeyPress += (_, args) => HandleTerminalKeyPress(args);
        _terminal.MouseUp += (_, _) => MoveCaretToInputEnd();
        var status = new StatusStrip();
        status.Items.Add(_status);
        var terminalLayout = new Panel { Dock = DockStyle.Fill };
        terminalLayout.Controls.Add(_terminal);
        terminalLayout.Controls.Add(_completionBanner);
        Controls.Add(terminalLayout);
        Controls.Add(status);
        Controls.Add(commands);
        Shown += async (_, _) => await RunProgramAsync();
        FormClosing += (_, _) =>
        {
            _lifetime.Cancel();
            _stop.Cancel();
            _input.Writer.TryComplete();
        };
        FormClosed += (_, _) =>
        {
            ReleaseRunReservation();
            _lifetime.Dispose();
            _stop.Dispose();
        };
    }

    private async Task RunProgramAsync()
    {
        try
        {
            int exitCode = await _tasks.Enqueue(_taskName, async context =>
            {
                ProcessStartInfo startInfo = await _startInfoFactory(context.CancellationToken).ConfigureAwait(false);
                startInfo.UseShellExecute = false;
                startInfo.RedirectStandardInput = true;
                startInfo.RedirectStandardOutput = true;
                startInfo.RedirectStandardError = true;
                startInfo.CreateNoWindow = true;
                var utf8WithoutBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
                startInfo.StandardInputEncoding ??= utf8WithoutBom;
                startInfo.StandardOutputEncoding ??= utf8WithoutBom;
                startInfo.StandardErrorEncoding ??= utf8WithoutBom;
                context.AddMessage("System", $"Starting {startInfo.FileName} in the interactive terminal.");

                using var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
                if (!process.Start()) throw new InvalidOperationException($"Could not start '{startInfo.FileName}'.");
                using var runCancellation = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, _lifetime.Token, _stop.Token);
                AppendOutput($"$ {startInfo.FileName}{Environment.NewLine}");
                PostToUi(() =>
                {
                    _terminal.ReadOnly = false;
                    _terminal.AppendText(Environment.NewLine);
                    _inputStart = _terminal.TextLength;
                    _stopButton.Enabled = true;
                    _terminal.Focus();
                    SetStatus("Program running. Type input in the console and press Enter.");
                });

                Task standardOutput = PumpOutputAsync(process.StandardOutput, runCancellation.Token);
                Task standardError = PumpOutputAsync(process.StandardError, runCancellation.Token);
                Task input = PumpInputAsync(process, runCancellation.Token);
                try
                {
                    await process.WaitForExitAsync(runCancellation.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    if (!process.HasExited) process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                    throw;
                }
                finally
                {
                    _input.Writer.TryComplete();
                    runCancellation.Cancel();
                    try { await Task.WhenAll(standardOutput, standardError).ConfigureAwait(false); }
                    catch (OperationCanceledException) { }
                    try { await input.ConfigureAwait(false); }
                    catch (OperationCanceledException) { }
                    catch (IOException) when (process.HasExited) { }
                }
                context.AddMessage("System", $"Program exited with code {process.ExitCode}; terminal output retained.");
                return process.ExitCode;
            }, _lifetime.Token);
            MarkFinished(exitCode, stopped: false);
        }
        catch (OperationCanceledException)
        {
            MarkFinished(null, stopped: true);
        }
        catch (Exception exception)
        {
            AppendOutput($"{Environment.NewLine}Terminal error: {exception.Message}{Environment.NewLine}");
            MarkFinished(null, stopped: false);
            _report(exception, _taskName);
        }
        finally
        {
            ReleaseRunReservation();
        }
    }

    private void ReleaseRunReservation() => Interlocked.Exchange(ref _runReservation, null)?.Dispose();

    private async Task PumpOutputAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        char[] buffer = new char[2048];
        while (true)
        {
            int count = await reader.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
            if (count == 0) return;
            AppendOutput(new string(buffer, 0, count));
        }
    }

    private async Task PumpInputAsync(Process process, CancellationToken cancellationToken)
    {
        await foreach (string line in _input.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            try
            {
                await process.StandardInput.WriteLineAsync(line.AsMemory(), cancellationToken).ConfigureAwait(false);
                await process.StandardInput.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (IOException) when (process.HasExited) { return; }
        }
    }

    private void SendInputLine()
    {
        if (_finished || _inputStart < 0) return;
        string currentText = _terminal.Text;
        _inputStart = Math.Clamp(_inputStart, 0, Math.Min(currentText.Length, _terminal.TextLength));
        string line = currentText[_inputStart..];
        if (!_input.Writer.TryWrite(line))
        {
            SetStatus("The program is no longer accepting input.");
            return;
        }
        _terminal.ReadOnly = true;
        _terminal.AppendText(Environment.NewLine);
        _inputStart = -1;
        _terminal.ReadOnly = false;
        _inputStart = _terminal.TextLength;
        _terminal.SelectionStart = _inputStart;
        _terminal.ScrollToCaret();
        _terminal.Focus();
    }

    private void MarkFinished(int? exitCode, bool stopped)
    {
        if (IsDisposed || Disposing) return;
        _finished = true;
        _inputStart = -1;
        _terminal.ReadOnly = true;
        _stopButton.Enabled = false;
        _completionBanner.Text = stopped ? "Program has been stopped." : exitCode is int code
            ? $"Program has finished (exit code {code})."
            : "Program did not start.";
        _completionBanner.Visible = true;
        SetStatus(stopped ? "Program stopped; terminal output retained." : exitCode is int exitCodeValue
            ? $"Program exited with code {exitCodeValue}; terminal remains open."
            : "Program did not start; terminal remains open.");
    }

    private void AppendOutput(string text)
    {
        PostToUi(() =>
        {
            if (_inputStart >= 0)
            {
                string currentText = _terminal.Text;
                int inputStart = Math.Clamp(_inputStart, 0, Math.Min(currentText.Length, _terminal.TextLength));
                string pendingInput = currentText[inputStart..];
                _terminal.ReadOnly = true;
                _terminal.SelectionStart = inputStart;
                _terminal.SelectionLength = _terminal.TextLength - inputStart;
                _terminal.SelectedText = text;
                _terminal.ReadOnly = false;
                _terminal.AppendText(pendingInput);
                _inputStart = Math.Clamp(_terminal.TextLength - pendingInput.Length, 0, _terminal.TextLength);
            }
            else
            {
                _terminal.ReadOnly = false;
                _terminal.AppendText(text);
                _terminal.ReadOnly = true;
            }
            _terminal.SelectionStart = _terminal.TextLength;
            _terminal.ScrollToCaret();
        });
    }

    private void ClearTerminal()
    {
        if (_inputStart >= 0)
        {
            string currentText = _terminal.Text;
            int inputStart = Math.Clamp(_inputStart, 0, Math.Min(currentText.Length, _terminal.TextLength));
            string pendingInput = currentText[inputStart..];
            _terminal.Text = pendingInput;
            _inputStart = Math.Clamp(_terminal.TextLength - pendingInput.Length, 0, _terminal.TextLength);
            _terminal.SelectionStart = _terminal.TextLength;
            _terminal.ReadOnly = false;
        }
        else
        {
            _terminal.Clear();
        }
    }

    private void HandleTerminalKeyDown(KeyEventArgs args)
    {
        if (_inputStart < 0 || _finished) return;
        if (args.KeyCode == Keys.Enter && !args.Shift)
        {
            args.SuppressKeyPress = true;
            SendInputLine();
            return;
        }
        if (args.Control && args.KeyCode is Keys.A or Keys.V or Keys.X)
        {
            args.SuppressKeyPress = true;
            if (args.KeyCode == Keys.V && Clipboard.ContainsText())
                InsertConsoleInput(Clipboard.GetText());
            return;
        }
        if (args.KeyCode is Keys.Back or Keys.Delete)
        {
            if (_terminal.SelectionStart < _inputStart ||
                (args.KeyCode == Keys.Back && _terminal.SelectionLength == 0 && _terminal.SelectionStart == _inputStart))
                args.SuppressKeyPress = true;
            return;
        }
        if (!args.Control && !args.Alt && args.KeyCode is not (Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown))
            MoveCaretToInputEnd();
    }

    private void HandleTerminalKeyPress(KeyPressEventArgs args)
    {
        if (_inputStart < 0 || _finished) return;
        if (_terminal.SelectionStart < _inputStart) MoveCaretToInputEnd();
    }

    private void InsertConsoleInput(string text)
    {
        if (_inputStart < 0 || _finished) return;
        string safeText = text.Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", string.Empty, StringComparison.Ordinal);
        _terminal.SelectionStart = _terminal.TextLength;
        _terminal.SelectionLength = 0;
        _terminal.SelectedText = safeText;
    }

    private void MoveCaretToInputEnd()
    {
        if (_inputStart < 0 || _finished || _terminal.IsDisposed) return;
        if (_terminal.SelectionStart < _inputStart)
        {
            _terminal.SelectionStart = _terminal.TextLength;
            _terminal.SelectionLength = 0;
        }
    }

    private void SetStatus(string text)
    {
        if (IsDisposed || Disposing) return;
        if (InvokeRequired) { PostToUi(() => SetStatus(text)); return; }
        _status.Text = text;
    }

    private void PostToUi(Action action)
    {
        if (IsDisposed || Disposing || !IsHandleCreated) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(action); }
            catch (InvalidOperationException) { }
            return;
        }
        action();
    }
}
