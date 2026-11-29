namespace KatjeCompiler.Forms;

public sealed class ArduinoProjectDocument : Form
{
    private readonly BasicCompilerSettingsService _settings;
    private readonly AiTaskQueueService _tasks;
    private readonly ArduinoProjectWorkspaceService _workspace;
    private readonly Action<Exception, string> _report;
    private readonly string _projectDirectory;
    private readonly string _projectName;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Dictionary<string, FastColoredTextBox> _editors = new(StringComparer.OrdinalIgnoreCase);
    private readonly TabControl _sourceTabs = new() { Dock = DockStyle.Fill };
    private readonly ComboBox _boards = new() { DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = nameof(ArduinoBoard.DisplayName), Width = 300 };
    private readonly ComboBox _ports = new() { DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = nameof(ArduinoPort.DisplayName), Width = 340 };
    private readonly ComboBox _baud = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
    private readonly TextBox _serialSend = new() { Width = 260, PlaceholderText = "Text to send" };
    private readonly RichTextBox _serialLog = new() { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = true, Font = new Font("Consolas", 9F) };
    private readonly RichTextBox _output = new() { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = true, Font = new Font("Consolas", 9F) };
    private readonly FastColoredTextBox _combined = new() { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false, ShowLineNumbers = true, Font = new Font("Consolas", 10F) };
    private readonly TextBox _fqbn = new() { Width = 260 };
    private readonly TextBox _boardName = new() { Width = 220 };
    private readonly ToolStripStatusLabel _status = new("Loading Arduino project...") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripStatusLabel _pathStatus = new();
    private readonly ComboBox _simKind = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly ComboBox _simDirection = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
    private readonly TextBox _simPin = new() { Width = 80, PlaceholderText = "Pin" };
    private readonly TextBox _simData = new() { Width = 300, PlaceholderText = "Payload or value" };
    private readonly RichTextBox _simulationLog = new() { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = true, Font = new Font("Consolas", 9F) };
    private Channel<string>? _serialWrites;
    private CancellationTokenSource? _monitorCancellation;
    private bool _dirty;
    private bool _allowCloseAfterSave;
    private ArduinoProjectConfiguration? _configuration;

    public string? SourcePath => Path.Combine(_projectDirectory, "src", "setup.c");
    public Task SourceReady { get; private set; } = Task.CompletedTask;
    public string ProjectDirectory => _projectDirectory;
    public event Action<string?>? SourcePathChanged;

    public ArduinoProjectDocument(string projectDirectory, BasicCompilerSettingsService settings, AiTaskQueueService tasks,
        string applicationDataDirectory, Action<Exception, string> report)
    {
        _projectDirectory = Path.GetFullPath(projectDirectory);
        _projectName = Path.GetFileName(_projectDirectory);
        _settings = settings;
        _tasks = tasks;
        _workspace = new ArduinoProjectWorkspaceService(applicationDataDirectory);
        _report = report;
        Text = $"{_projectName} — Arduino Board Project";
        Width = 1260;
        Height = 880;
        MinimumSize = new Size(900, 650);
        ConfigureCombinedEditor();
        BuildLayout();
        SourceReady = LoadProjectAsync();
        Shown += async (_, _) => await SourceReady;
        FormClosing += async (_, args) =>
        {
            StopMonitor();
            if (_allowCloseAfterSave || !_dirty) return;
            args.Cancel = true;
            DialogResult choice = MessageBox.Show(this, "Save changes to this Arduino project before closing?", Text,
                MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (choice == DialogResult.Cancel) return;
            if (choice == DialogResult.Yes && !await SaveProjectAsync()) return;
            _allowCloseAfterSave = true;
            Close();
        };
        FormClosed += (_, _) =>
        {
            _lifetime.Cancel();
            _lifetime.Dispose();
        };
    }

    public void SaveProgram() => _ = SaveProjectAsync();
    public Task<bool> CompileProgram() => CompileAsync();

    private void BuildLayout()
    {
        _baud.Items.AddRange(["9600", "19200", "38400", "57600", "115200", "230400"]);
        _baud.SelectedItem = "115200";
        _simKind.Items.AddRange(["Pin", "Serial", "Network"]);
        _simKind.SelectedIndex = 0;
        _simDirection.Items.AddRange(["Send", "Receive"]);
        _simDirection.SelectedIndex = 0;

        var pages = new TabControl { Dock = DockStyle.Fill };
        var sourcePage = new TabPage("C Sections");
        sourcePage.Controls.Add(_sourceTabs);
        var generatedPage = new TabPage("Combined Sketch");
        generatedPage.Controls.Add(_combined);
        var buildPage = new TabPage("Build Output");
        buildPage.Controls.Add(_output);
        var communicationsPage = new TabPage("Serial Monitor");
        communicationsPage.Controls.Add(BuildSerialPanel());
        var simulationPage = new TabPage("Board Simulation Log");
        simulationPage.Controls.Add(BuildSimulationPanel());
        pages.TabPages.AddRange([sourcePage, generatedPage, buildPage, communicationsPage, simulationPage]);

        var commands = new ToolStrip { Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden };
        commands.Items.Add(new ToolStripButton("Save", null, async (_, _) => await SaveProjectAsync()) { ToolTipText = "Save all C sections and board selection" });
        commands.Items.Add(new ToolStripButton("Add C Section", null, (_, _) => _ = AddSectionAsync()) { ToolTipText = "Add another C source section to the project" });
        commands.Items.Add(new ToolStripSeparator());
        commands.Items.Add(new ToolStripButton("Compile (F7)", null, async (_, _) => await CompileAsync()) { ToolTipText = "Compile all C sections for the selected board" });
        commands.Items.Add(new ToolStripButton("Upload", null, async (_, _) => await UploadAsync()) { ToolTipText = "Compile and upload to the selected connected board" });
        commands.Items.Add(new ToolStripSeparator());
        commands.Items.Add(new ToolStripButton("Detect Boards", null, async (_, _) => await RefreshPortsAsync()) { ToolTipText = "Detect connected boards and serial ports" });
        commands.Items.Add(new ToolStripButton("Install Core", null, async (_, _) => await InstallCoreAsync()) { ToolTipText = "Install a board package using Arduino CLI" });
        commands.Items.Add(new ToolStripButton("Install Library", null, async (_, _) => await InstallLibraryAsync()) { ToolTipText = "Install an Arduino library using Arduino CLI" });

        var boardPanel = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(4) };
        boardPanel.Controls.Add(new Label { Text = "Installed boards:", AutoSize = true, Padding = new Padding(0, 7, 0, 0) });
        boardPanel.Controls.Add(_boards);
        var loadBoards = new Button { Text = "Load boards", AutoSize = true };
        loadBoards.Click += async (_, _) => await RefreshBoardsAsync();
        boardPanel.Controls.Add(loadBoards);
        boardPanel.Controls.Add(new Label { Text = "Board:", AutoSize = true, Padding = new Padding(0, 7, 0, 0) });
        boardPanel.Controls.Add(_boardName);
        boardPanel.Controls.Add(new Label { Text = "FQBN:", AutoSize = true, Padding = new Padding(0, 7, 0, 0) });
        boardPanel.Controls.Add(_fqbn);
        _boards.SelectedIndexChanged += (_, _) =>
        {
            if (_boards.SelectedItem is ArduinoBoard board)
            {
                _fqbn.Text = board.Fqbn;
                _boardName.Text = board.Name;
            }
        };
        var saveBoard = new Button { Text = "Save board", AutoSize = true };
        saveBoard.Click += async (_, _) => await SaveProjectAsync();
        boardPanel.Controls.Add(saveBoard);
        _fqbn.TextChanged += (_, _) => MarkDirty();
        _boardName.TextChanged += (_, _) => MarkDirty();

        var status = new StatusStrip();
        status.Items.AddRange([_status, _pathStatus]);
        var layout = new Panel { Dock = DockStyle.Fill };
        layout.Controls.Add(pages);
        layout.Controls.Add(status);
        layout.Controls.Add(commands);
        layout.Controls.Add(boardPanel);
        Controls.Add(layout);
    }

    private Control BuildSerialPanel()
    {
        var panel = new Panel { Dock = DockStyle.Fill };
        var controls = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(4) };
        controls.Controls.Add(new Label { Text = "Port:", AutoSize = true, Padding = new Padding(0, 7, 0, 0) });
        controls.Controls.Add(_ports);
        controls.Controls.Add(new Label { Text = "Baud:", AutoSize = true, Padding = new Padding(0, 7, 0, 0) });
        controls.Controls.Add(_baud);
        var refresh = new Button { Text = "Detect", AutoSize = true };
        refresh.Click += async (_, _) => await RefreshPortsAsync();
        controls.Controls.Add(refresh);
        var start = new Button { Text = "Start monitor", AutoSize = true };
        start.Click += async (_, _) => await StartMonitorAsync();
        controls.Controls.Add(start);
        var stop = new Button { Text = "Stop monitor", AutoSize = true };
        stop.Click += (_, _) => StopMonitor();
        controls.Controls.Add(stop);
        controls.Controls.Add(_serialSend);
        var send = new Button { Text = "Send", AutoSize = true };
        send.Click += (_, _) => SendSerial();
        controls.Controls.Add(send);
        panel.Controls.Add(_serialLog);
        panel.Controls.Add(controls);
        return panel;
    }

    private Control BuildSimulationPanel()
    {
        var panel = new Panel { Dock = DockStyle.Fill };
        var commands = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(5) };
        commands.Controls.Add(new Label { Text = "Channel:", AutoSize = true, Padding = new Padding(0, 7, 0, 0) });
        commands.Controls.Add(_simKind);
        commands.Controls.Add(new Label { Text = "Direction:", AutoSize = true, Padding = new Padding(0, 7, 0, 0) });
        commands.Controls.Add(_simDirection);
        commands.Controls.Add(_simPin);
        commands.Controls.Add(_simData);
        var add = new Button { Text = "Log event", AutoSize = true };
        add.Click += (_, _) => LogSimulationEvent();
        commands.Controls.Add(add);
        panel.Controls.Add(_simulationLog);
        panel.Controls.Add(commands);
        return panel;
    }

    private void ConfigureCombinedEditor()
    {
        _combined.BackColor = Color.FromArgb(30, 30, 30);
        _combined.ForeColor = Color.Gainsboro;
        _combined.LineNumberColor = Color.Gray;
        _combined.IndentBackColor = Color.FromArgb(40, 40, 40);
        _combined.SelectionColor = Color.FromArgb(70, 90, 130);
        LanguageEditorStyling.Apply(_combined, CompilerCore.GetLanguage(".c"), ignoreCase: false);
    }

    private async Task LoadProjectAsync()
    {
        try
        {
            (ArduinoProjectConfiguration Configuration, IReadOnlyList<(string Path, string Source)> Sources) loaded =
                await _tasks.Enqueue("Load Arduino project", async context =>
                {
                    ArduinoProjectConfiguration configuration = await ArduinoProjectWorkspaceService.LoadConfigurationAsync(_projectDirectory, context.CancellationToken).ConfigureAwait(false);
                    IReadOnlyList<string> paths = await ArduinoProjectWorkspaceService.ListSourceFilesAsync(_projectDirectory, context.CancellationToken).ConfigureAwait(false);
                    var sources = new List<(string, string)>(paths.Count);
                    foreach (string path in paths)
                        sources.Add((path, await File.ReadAllTextAsync(path, context.CancellationToken).ConfigureAwait(false)));
                    if (sources.Count == 0) throw new InvalidDataException("The Arduino project has no .c source sections.");
                    return (configuration, (IReadOnlyList<(string, string)>)sources);
                }, _lifetime.Token);
            _configuration = loaded.Configuration;
            _boardName.Text = loaded.Configuration.BoardName;
            _fqbn.Text = loaded.Configuration.BoardFqbn;
            foreach ((string path, string source) in loaded.Sources) AddEditor(path, source);
            _dirty = false;
            _pathStatus.Text = _projectDirectory;
            UpdateTitle();
            SourcePathChanged?.Invoke(SourcePath);
            SetStatus($"Loaded {loaded.Sources.Count} C section(s). Arduino CLI compilation targets this board's Arduino C++ toolchain.");
            await RefreshBoardsAsync();
            await RefreshPortsAsync();
        }
        catch (OperationCanceledException) { }
        catch (Exception exception)
        {
            SetStatus("Could not load Arduino project.");
            _report(exception, "Load Arduino project");
        }
    }

    private void AddEditor(string path, string source)
    {
        string fullPath = Path.GetFullPath(path);
        var editor = new FastColoredTextBox { Dock = DockStyle.Fill, WordWrap = false, ShowLineNumbers = true, Font = new Font("Consolas", 11F) };
        editor.BackColor = Color.FromArgb(30, 30, 30);
        editor.ForeColor = Color.Gainsboro;
        editor.LineNumberColor = Color.Gray;
        editor.IndentBackColor = Color.FromArgb(40, 40, 40);
        editor.SelectionColor = Color.FromArgb(70, 90, 130);
        editor.Text = source;
        LanguageEditorStyling.Apply(editor, CompilerCore.GetLanguage(".c"), ignoreCase: false);
        editor.TextChanged += (_, _) => { MarkDirty(); UpdateTitle(); };
        var page = new TabPage(Path.GetFileName(fullPath)) { Tag = fullPath };
        page.Controls.Add(editor);
        _sourceTabs.TabPages.Add(page);
        _editors.Add(fullPath, editor);
        _sourceTabs.SelectedTab = page;
    }

    private async Task AddSectionAsync()
    {
        using var picker = new SaveFileDialog
        {
            Title = "Add C section to Arduino project",
            InitialDirectory = Path.Combine(_projectDirectory, "src"),
            FileName = "section.c",
            DefaultExt = "c",
            AddExtension = true,
            Filter = "C source files (*.c)|*.c"
        };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        string sourceDirectory = Path.GetFullPath(Path.Combine(_projectDirectory, "src"));
        string path = Path.GetFullPath(picker.FileName);
        if (!string.Equals(Path.GetDirectoryName(path), sourceDirectory, StringComparison.OrdinalIgnoreCase))
        {
            SetStatus("Additional C sections must be saved directly in the project's src folder.");
            return;
        }
        if (_editors.ContainsKey(path)) { SetStatus("A section with that filename already exists."); return; }
        try
        {
            await _tasks.Enqueue("Add Arduino C section", async context =>
            {
                try
                {
                    await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous);
                    await stream.FlushAsync(context.CancellationToken).ConfigureAwait(false);
                }
                catch (IOException) when (File.Exists(path))
                {
                    throw new IOException($"A section named '{Path.GetFileName(path)}' already exists.");
                }
                return true;
            }, _lifetime.Token);
            AddEditor(path, string.Empty);
            MarkDirty();
            SetStatus($"Added section {Path.GetFileName(path)}.");
        }
        catch (OperationCanceledException) { SetStatus("Adding C section cancelled."); }
        catch (Exception exception)
        {
            SetStatus("Could not add C section.");
            _report(exception, "Add Arduino C section");
        }
    }

    private async Task<bool> SaveProjectAsync()
    {
        if (_configuration is null) return false;
        string fqbn = _fqbn.Text.Trim();
        if (string.IsNullOrWhiteSpace(fqbn)) { SetStatus("Enter a board FQBN before saving."); return false; }
        var configuration = new ArduinoProjectConfiguration(fqbn, string.IsNullOrWhiteSpace(_boardName.Text) ? fqbn : _boardName.Text.Trim());
        Dictionary<string, string> sources = _editors.ToDictionary(pair => pair.Key, pair => pair.Value.Text, StringComparer.OrdinalIgnoreCase);
        try
        {
            await _tasks.Enqueue("Save Arduino project", async context =>
            {
                BasicProjectWorkspaceService.ValidateProjectName(_projectName);
                foreach ((string path, string text) in sources)
                {
                    context.CancellationToken.ThrowIfCancellationRequested();
                    string old = await File.ReadAllTextAsync(path, context.CancellationToken).ConfigureAwait(false);
                    if (!string.Equals(old, text, StringComparison.Ordinal))
                    {
                        string backupPath = Path.Combine(_projectDirectory, "backups", $"{Path.GetFileNameWithoutExtension(path)}-{DateTime.Now:yyyyMMdd-HHmmssfffffff}.bak");
                        Directory.CreateDirectory(Path.GetDirectoryName(backupPath)!);
                        await File.WriteAllTextAsync(backupPath, old, context.CancellationToken).ConfigureAwait(false);
                        await File.WriteAllTextAsync(path, text, context.CancellationToken).ConfigureAwait(false);
                    }
                }
                await ArduinoProjectWorkspaceService.SaveConfigurationAsync(_projectDirectory, configuration, context.CancellationToken).ConfigureAwait(false);
                return true;
            }, _lifetime.Token);
            _configuration = configuration;
            _dirty = false;
            UpdateTitle();
            SetStatus("Arduino project saved.");
            return true;
        }
        catch (OperationCanceledException) { SetStatus("Save cancelled."); return false; }
        catch (Exception exception)
        {
            SetStatus("Could not save Arduino project.");
            _report(exception, "Save Arduino project");
            return false;
        }
    }

    private async Task<bool> CompileAsync()
    {
        if (!await SaveProjectAsync()) return false;
        try
        {
            SetStatus("Queued Arduino compilation...");
            _output.Clear();
            (ArduinoCliResult Result, string CombinedSource) build = await _tasks.Enqueue("Compile Arduino project", async context =>
            {
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string cliPath = _workspace.FindArduinoCli(settings)
                    ?? throw new FileNotFoundException("Arduino CLI was not found. Expected Libraries\\ArduinoData\\arduino-cli.exe in application data, the project root, or the application folder.");
                ArduinoProjectConfiguration configuration = _configuration!;
                (string SketchDirectory, string CombinedSource) sketch = await WriteMergedSketchAsync(configuration.BoardFqbn, context.CancellationToken).ConfigureAwait(false);
                string outputDirectory = Path.Combine(_projectDirectory, "bin", SafePathSegment(configuration.BoardFqbn));
                string buildDirectory = Path.Combine(_projectDirectory, "obj", "build", SafePathSegment(configuration.BoardFqbn));
                context.AddMessage("System", $"Compiling for {configuration.BoardName} ({configuration.BoardFqbn}) with Arduino CLI.");
                ArduinoCliResult result = await ArduinoProjectWorkspaceService.CompileAsync(cliPath, configuration.BoardFqbn, sketch.SketchDirectory,
                    outputDirectory, buildDirectory, context.CancellationToken).ConfigureAwait(false);
                return (result, sketch.CombinedSource);
            }, _lifetime.Token);
            _output.Text = build.Result.CombinedOutput;
            _combined.Text = build.CombinedSource;
            SetStatus("Arduino compilation succeeded.");
            return true;
        }
        catch (OperationCanceledException) { SetStatus("Arduino compilation cancelled."); return false; }
        catch (Exception exception)
        {
            _output.Text = exception.Message;
            SetStatus("Arduino compilation failed; see Build Output.");
            _report(exception, "Compile Arduino project");
            return false;
        }
    }

    private async Task UploadAsync()
    {
        if (!await CompileAsync()) return;
        if (_ports.SelectedItem is not ArduinoPort port) { SetStatus("Detect and select a connected board port first."); return; }
        try
        {
            SetStatus($"Uploading to {port.Address}...");
            ArduinoCliResult result = await _tasks.Enqueue("Upload Arduino project", async context =>
            {
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string cliPath = _workspace.FindArduinoCli(settings)
                    ?? throw new FileNotFoundException("Arduino CLI was not found.");
                string sketchDirectory = Path.Combine(_projectDirectory, "obj", "sketch", SafePathSegment(_projectName));
                return await ArduinoProjectWorkspaceService.UploadAsync(cliPath, _configuration!.BoardFqbn, port.Address,
                    sketchDirectory, context.CancellationToken).ConfigureAwait(false);
            }, _lifetime.Token);
            _output.Text = result.CombinedOutput;
            SetStatus($"Upload to {port.Address} succeeded.");
        }
        catch (OperationCanceledException) { SetStatus("Upload cancelled."); }
        catch (Exception exception)
        {
            _output.Text = exception.Message;
            SetStatus("Upload failed; see Build Output.");
            _report(exception, "Upload Arduino project");
        }
    }

    private async Task<(string SketchDirectory, string CombinedSource)> WriteMergedSketchAsync(string fqbn, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> files = await ArduinoProjectWorkspaceService.ListSourceFilesAsync(_projectDirectory, cancellationToken).ConfigureAwait(false);
        var merged = new StringBuilder("#include <Arduino.h>\n\n");
        foreach (string path in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            merged.Append("// Section: ").Append(Path.GetFileName(path)).Append("\n");
            merged.Append(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false)).Append("\n\n");
        }
        string safeBoard = SafePathSegment(fqbn);
        string sketchName = SafePathSegment(_projectName);
        string sketchDirectory = Path.Combine(_projectDirectory, "obj", "sketch", sketchName);
        Directory.CreateDirectory(sketchDirectory);
        string generatedPath = Path.Combine(_projectDirectory, "obj", $"{_projectName}-{safeBoard}.generated.c");
        await File.WriteAllTextAsync(generatedPath, merged.ToString(), cancellationToken).ConfigureAwait(false);
        string sketchPath = Path.Combine(sketchDirectory, sketchName + ".ino");
        await File.WriteAllTextAsync(sketchPath, merged.ToString(), cancellationToken).ConfigureAwait(false);
        Log.Information("Generated combined Arduino C sections at {GeneratedSourcePath} for sketch {SketchPath}", generatedPath, sketchPath);
        return (sketchDirectory, merged.ToString());
    }

    private async Task RefreshBoardsAsync()
    {
        try
        {
            IReadOnlyList<ArduinoBoard> boards = await _tasks.Enqueue("List available Arduino boards", async context =>
            {
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string cliPath = _workspace.FindArduinoCli(settings)
                    ?? throw new FileNotFoundException("Arduino CLI was not found. Install it under Libraries\\ArduinoData or check the IDE data folder.");
                return await ArduinoProjectWorkspaceService.ListBoardsAsync(cliPath, context.CancellationToken).ConfigureAwait(false);
            }, _lifetime.Token);
            _boards.BeginUpdate();
            _boards.Items.Clear();
            _boards.Items.AddRange(boards.Cast<object>().ToArray());
            _boards.EndUpdate();
            if (_configuration is not null)
                _boards.SelectedItem = boards.FirstOrDefault(board => board.Fqbn.Equals(_configuration.BoardFqbn, StringComparison.OrdinalIgnoreCase));
            SetStatus(boards.Count == 0 ? "No boards listed by Arduino CLI; enter an FQBN or install a board core." : $"Loaded {boards.Count} board definition(s).");
        }
        catch (OperationCanceledException) { }
        catch (FileNotFoundException exception)
        {
            SetStatus(exception.Message);
        }
        catch (Exception exception)
        {
            SetStatus("Could not list Arduino board definitions.");
            _report(exception, "List Arduino boards");
        }
    }

    private async Task RefreshPortsAsync()
    {
        try
        {
            IReadOnlyList<ArduinoPort> ports = await _tasks.Enqueue("Detect connected Arduino boards", async context =>
            {
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string cliPath = _workspace.FindArduinoCli(settings)
                    ?? throw new FileNotFoundException("Arduino CLI was not found. Install it under Libraries\\ArduinoData or check the IDE data folder.");
                return await ArduinoProjectWorkspaceService.ListPortsAsync(cliPath, context.CancellationToken).ConfigureAwait(false);
            }, _lifetime.Token);
            object? previous = _ports.SelectedItem;
            _ports.BeginUpdate();
            _ports.Items.Clear();
            _ports.Items.AddRange(ports.Cast<object>().ToArray());
            _ports.EndUpdate();
            if (previous is ArduinoPort old)
                _ports.SelectedItem = ports.FirstOrDefault(port => port.Address.Equals(old.Address, StringComparison.OrdinalIgnoreCase));
            if (_ports.SelectedIndex < 0 && ports.Count > 0) _ports.SelectedIndex = 0;
            SetStatus(ports.Count == 0 ? "No connected boards detected by Arduino CLI." : $"Detected {ports.Count} serial port/board match(es).");
            foreach (ArduinoPort port in ports)
                AppendLog(_serialLog, $"Detected {port.Address} {port.Protocol} {port.BoardName} {port.BoardFqbn}".Trim());
        }
        catch (OperationCanceledException) { }
        catch (FileNotFoundException exception)
        {
            SetStatus(exception.Message);
        }
        catch (Exception exception)
        {
            SetStatus("Board detection failed.");
            _report(exception, "Detect connected Arduino boards");
        }
    }

    private async Task InstallCoreAsync()
    {
        string[] parts = _fqbn.Text.Trim().Split(':');
        if (parts.Length < 2) { SetStatus("Enter an FQBN before installing its board core."); return; }
        try
        {
            string packageId = $"{parts[0]}:{parts[1]}";
            SetStatus($"Installing Arduino board package {packageId}...");
            ArduinoCliResult result = await _tasks.Enqueue("Install Arduino board package", async context =>
            {
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string cliPath = _workspace.FindArduinoCli(settings) ?? throw new FileNotFoundException("Arduino CLI was not found.");
                return await ArduinoProjectWorkspaceService.InstallCoreAsync(cliPath, packageId, context.CancellationToken).ConfigureAwait(false);
            }, _lifetime.Token);
            _output.Text = result.CombinedOutput;
            SetStatus($"Installed board package {packageId}.");
        }
        catch (OperationCanceledException) { SetStatus("Board package installation cancelled."); }
        catch (Exception exception) { _output.Text = exception.Message; SetStatus("Board package installation failed."); _report(exception, "Install Arduino board package"); }
    }

    private async Task InstallLibraryAsync()
    {
        using var dialog = new ArduinoTextPrompt("Install Arduino Library", "Enter library name or Library Manager identifier:");
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            SetStatus($"Installing Arduino library {dialog.Value}...");
            ArduinoCliResult result = await _tasks.Enqueue("Install Arduino library", async context =>
            {
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string cliPath = _workspace.FindArduinoCli(settings) ?? throw new FileNotFoundException("Arduino CLI was not found.");
                return await ArduinoProjectWorkspaceService.InstallLibraryAsync(cliPath, dialog.Value, context.CancellationToken).ConfigureAwait(false);
            }, _lifetime.Token);
            _output.Text = result.CombinedOutput;
            SetStatus($"Installed library {dialog.Value}.");
        }
        catch (OperationCanceledException) { SetStatus("Library installation cancelled."); }
        catch (Exception exception) { _output.Text = exception.Message; SetStatus("Library installation failed."); _report(exception, "Install Arduino library"); }
    }

    private async Task StartMonitorAsync()
    {
        if (_ports.SelectedItem is not ArduinoPort port) { SetStatus("Select a detected serial port first."); return; }
        if (!int.TryParse(_baud.SelectedItem as string, NumberStyles.None, CultureInfo.InvariantCulture, out int baudRate))
        { SetStatus("Select a valid baud rate."); return; }
        StopMonitor();
        Channel<string> outgoing = Channel.CreateUnbounded<string>();
        _serialWrites = outgoing;
        CancellationTokenSource monitorCancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _monitorCancellation = monitorCancellation;
        SetStatus($"Opening serial monitor on {port.Address}...");
        try
        {
            await _tasks.Enqueue($"Serial monitor {port.Address}", async context =>
            {
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string cliPath = _workspace.FindArduinoCli(settings) ?? throw new FileNotFoundException("Arduino CLI was not found.");
                await ArduinoProjectWorkspaceService.MonitorPortAsync(cliPath, port.Address, baudRate,
                    line => AppendLog(_serialLog, $"RX {DateTime.Now:HH:mm:ss.fff} {line}"), outgoing.Reader, context.CancellationToken).ConfigureAwait(false);
                return true;
            }, monitorCancellation.Token);
            SetStatus("Serial monitor stopped.");
        }
        catch (OperationCanceledException) { SetStatus("Serial monitor stopped."); }
        catch (Exception exception) { SetStatus("Serial monitor failed."); _report(exception, "Arduino serial monitor"); }
        finally
        {
            if (ReferenceEquals(_monitorCancellation, monitorCancellation))
            {
                outgoing.Writer.TryComplete();
                _serialWrites = null;
                _monitorCancellation = null;
                monitorCancellation.Dispose();
            }
        }
    }

    private void StopMonitor()
    {
        if (_monitorCancellation is null) return;
        _serialWrites?.Writer.TryComplete();
        _serialWrites = null;
        _monitorCancellation.Cancel();
        _monitorCancellation.Dispose();
        _monitorCancellation = null;
    }

    private void SendSerial()
    {
        string text = _serialSend.Text;
        if (string.IsNullOrEmpty(text)) return;
        if (_monitorCancellation is null || _serialWrites is null || !_serialWrites.Writer.TryWrite(text))
        { SetStatus("Start the serial monitor before sending data."); return; }
        AppendLog(_serialLog, $"TX {DateTime.Now:HH:mm:ss.fff} {text}");
        _serialSend.Clear();
    }

    private void LogSimulationEvent()
    {
        string kind = _simKind.SelectedItem as string ?? "Pin";
        string direction = _simDirection.SelectedItem as string ?? "Send";
        string pin = _simPin.Text.Trim();
        string data = _simData.Text.Trim();
        if (kind == "Pin" && string.IsNullOrWhiteSpace(pin)) { SetStatus("Enter a pin name or number for a pin event."); return; }
        if (string.IsNullOrWhiteSpace(data)) { SetStatus("Enter an event value or communication payload."); return; }
        string detail = kind == "Pin" ? $"pin {pin}" : kind;
        AppendLog(_simulationLog, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {direction} {detail}: {data}");
        _simData.Clear();
        SetStatus("Simulation event logged. This view records test events; it does not emulate firmware or electrical behavior.");
    }

    private void MarkDirty()
    {
        _dirty = true;
        UpdateTitle();
    }

    private void UpdateTitle() => Text = $"{_projectName}{(_dirty ? " *" : string.Empty)} — Arduino Board Project";

    private void SetStatus(string text) => _status.Text = text;

    private void AppendLog(RichTextBox target, string message)
    {
        if (IsDisposed || Disposing) return;
        if (target.InvokeRequired)
        {
            try { target.BeginInvoke(() => AppendLog(target, message)); }
            catch (InvalidOperationException) when (IsDisposed || Disposing) { }
            return;
        }
        target.AppendText(message + Environment.NewLine);
        target.SelectionStart = target.TextLength;
        target.ScrollToCaret();
    }

    private static string SafePathSegment(string value) => string.Concat(value.Select(character =>
        char.IsAsciiLetterOrDigit(character) || character is '-' or '_' ? character : '_'));
}

internal sealed class ArduinoTextPrompt : Form
{
    private readonly TextBox _value = new() { Dock = DockStyle.Top };
    public string Value => _value.Text.Trim();

    public ArduinoTextPrompt(string title, string prompt)
    {
        Text = title;
        Width = 500;
        Height = 180;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 3 };
        layout.Controls.Add(new Label { Text = prompt, AutoSize = true });
        layout.Controls.Add(_value);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        var ok = new Button { Text = "Install", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        buttons.Controls.AddRange([ok, cancel]);
        layout.Controls.Add(buttons);
        Controls.Add(layout);
        AcceptButton = ok;
        CancelButton = cancel;
    }
}
