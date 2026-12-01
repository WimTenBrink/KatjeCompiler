namespace KatjeCompiler.Forms;

public sealed class ArduinoProjectDocument : Form
{
    private readonly BasicCompilerSettingsService _settings;
    private readonly AiTaskQueueService _tasks;
    private readonly AiProviderVaultService _providerVault;
    private readonly AiModelCatalogService _modelCatalog;
    private readonly ArduinoProjectWorkspaceService _workspace;
    private readonly ArduinoBoardManagerService _boardCatalog;
    private readonly ArduinoBoardListCache _boardCache;
    private readonly Action<Exception, string> _report;
    private readonly ProjectFilesPage _projectFiles;
    private readonly ArduinoProjectHelpPage _helpPage;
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
    private readonly RichTextBox _output = new() { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false, ScrollBars = RichTextBoxScrollBars.Both, Font = new Font("Consolas", 11F) };
    private readonly RichTextBox _assemblyOutput = new() { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false, ScrollBars = RichTextBoxScrollBars.Both, Font = new Font("Consolas", 10F) };
    private readonly FastColoredTextBox _combined = new() { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false, ShowLineNumbers = true, Font = new Font("Consolas", 10F) };
    private readonly TabControl _pages = new() { Dock = DockStyle.Fill };
    private readonly ToolStripButton _saveCommand = new("Save");
    private readonly ToolStripButton _compileCommand = new("Compile (F7)");
    private readonly ToolStripButton _uploadCommand = new("Upload");
    private readonly ToolStripButton _generateCommand = new("Generate combined code");
    private int _operationActive;
    private bool _loadingBoardChoices;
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
    private sealed record ArduinoBuildArtifact(ArduinoCliResult Result, string CombinedSource, ArduinoAssemblyResult? Assembly);

    public string? SourcePath => Path.Combine(_projectDirectory, "src", "setup.c");
    public Task SourceReady { get; private set; } = Task.CompletedTask;
    public string ProjectDirectory => _projectDirectory;
    public event Action<string?>? SourcePathChanged;

    public ArduinoProjectDocument(string projectDirectory, BasicCompilerSettingsService settings, AiTaskQueueService tasks,
        AiProviderVaultService providerVault, AiModelCatalogService modelCatalog, string applicationDataDirectory,
        ArduinoBoardListCache boardCache, Action<Exception, string> report, Action<string> openProjectFile)
    {
        _projectDirectory = Path.GetFullPath(projectDirectory);
        _projectName = Path.GetFileName(_projectDirectory);
        _settings = settings;
        _tasks = tasks;
        _providerVault = providerVault;
        _modelCatalog = modelCatalog;
        _workspace = new ArduinoProjectWorkspaceService(applicationDataDirectory);
        _boardCatalog = new ArduinoBoardManagerService(applicationDataDirectory);
        _boardCache = boardCache;
        _report = report;
        _projectFiles = new ProjectFilesPage(_tasks, _ => Task.FromResult(_projectDirectory), openProjectFile, _report);
        _helpPage = new ArduinoProjectHelpPage(_tasks, _lifetime.Token);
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
            _projectFiles.Dispose();
            _lifetime.Dispose();
        };
    }

    public void SaveProgram()
    {
        if (Volatile.Read(ref _operationActive) != 0) { SetStatus("Save is unavailable while an Arduino build or upload is running."); return; }
        _ = SaveProjectAsync();
    }

    public Task<bool> CompileProgram() => CompileAsync();
    public Task GenerateSharedCodeProgram() => GenerateSharedCodeAsync();
    public Task UploadProgram() => UploadAsync();
    public Task RefreshConnectedBoardsProgram() => RefreshPortsAsync();
    public Task InstallBoardCoreProgram() => InstallCoreAsync();
    public Task InstallLibraryProgram() => InstallLibraryAsync();
    public Task AddSourceSectionProgram() => AddSectionAsync();
    public Task StartSerialMonitorProgram() => StartMonitorAsync();
    public void StopSerialMonitorProgram() => StopMonitor();

    private void BuildLayout()
    {
        _baud.Items.AddRange(["9600", "19200", "38400", "57600", "115200", "230400"]);
        _baud.SelectedItem = "115200";
        _simKind.Items.AddRange(["Pin", "Serial", "Network"]);
        _simKind.SelectedIndex = 0;
        _simDirection.Items.AddRange(["Send", "Receive"]);
        _simDirection.SelectedIndex = 0;

        var pages = _pages;
        var sourcePage = new TabPage("C Sections");
        sourcePage.Controls.Add(_sourceTabs);
        var generatedPage = new TabPage("Generated Combined Code");
        var generatedLayout = new Panel { Dock = DockStyle.Fill };
        var generatedInfo = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(6),
            Text = "The IDE saves the .c sections, concatenates setup.c then main.c then other sections, writes a combined .generated.c file, and stages the same source as an .ino sketch. Arduino CLI then compiles that sketch using the selected board's core toolchain (Arduino APIs are generally C++)."
        };
        generatedLayout.Controls.Add(_combined);
        generatedLayout.Controls.Add(generatedInfo);
        generatedPage.Controls.Add(generatedLayout);
        var buildPage = new TabPage("Build Output");
        var buildLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        buildLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        buildLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        buildLayout.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            Padding = new Padding(6),
            Text = "Compile invokes Arduino CLI for the selected board. Full CLI and compiler command lines, live compiler output, and linker diagnostics appear below. Successful builds also generate the sketch's board-specific assembly in Assembly Output."
        }, 0, 0);
        buildLayout.Controls.Add(_output, 0, 1);
        buildPage.Controls.Add(buildLayout);
        var assemblyPage = new TabPage("Assembly Output");
        assemblyPage.Controls.Add(_assemblyOutput);
        var communicationsPage = new TabPage("Serial Monitor");
        communicationsPage.Controls.Add(BuildSerialPanel());
        var simulationPage = new TabPage("Board Simulation Log");
        simulationPage.Controls.Add(BuildSimulationPanel());
        var projectFilesPage = new TabPage("Project Files");
        projectFilesPage.Controls.Add(_projectFiles);
        var helpPage = _helpPage;
        pages.TabPages.AddRange([sourcePage, generatedPage, buildPage, assemblyPage, communicationsPage, simulationPage, projectFilesPage, helpPage]);

        var commands = new ToolStrip { Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden };
        _saveCommand.ToolTipText = "Save all C sections and the selected board";
        _saveCommand.Click += async (_, _) => await SaveProjectAsync();
        commands.Items.Add(_saveCommand);
        commands.Items.Add(new ToolStripButton("Add C Section", null, (_, _) => _ = AddSectionAsync()) { ToolTipText = "Add another C source section to the project" });
        commands.Items.Add(new ToolStripButton("Ask AI", null, (_, _) => OpenAiAssistant()) { ToolTipText = "Ask the configured AI provider to propose Arduino project changes" });
        commands.Items.Add(new ToolStripSeparator());
        _generateCommand.ToolTipText = "Generate and display the shared C/C++ sketch without compiling";
        _generateCommand.Click += async (_, _) => await GenerateSharedCodeAsync();
        commands.Items.Add(_generateCommand);
        _compileCommand.ToolTipText = "Save, combine all C sections, and compile with Arduino CLI";
        _compileCommand.Click += async (_, _) => await CompileAsync();
        commands.Items.Add(_compileCommand);
        _uploadCommand.ToolTipText = "Compile then upload the active board build over the selected port";
        _uploadCommand.Click += async (_, _) => await UploadAsync();
        commands.Items.Add(_uploadCommand);
        commands.Items.Add(new ToolStripSeparator());
        commands.Items.Add(new ToolStripButton("Detect Boards", null, async (_, _) => await RefreshPortsAsync()) { ToolTipText = "Detect connected boards and serial ports" });
        commands.Items.Add(new ToolStripButton("Install Core", null, async (_, _) => await InstallCoreAsync()) { ToolTipText = "Install a board package using Arduino CLI" });
        commands.Items.Add(new ToolStripButton("Install Library", null, async (_, _) => await InstallLibraryAsync()) { ToolTipText = "Install an Arduino library using Arduino CLI" });

        var boardPanel = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(4) };
        boardPanel.Controls.Add(new Label { Text = "Target board:", AutoSize = true, Padding = new Padding(0, 7, 0, 0) });
        _boards.Width = 560;
        _boards.DropDownWidth = 760;
        boardPanel.Controls.Add(_boards);
        var loadBoards = new Button { Text = "Refresh boards", AutoSize = true };
        loadBoards.Click += async (_, _) => await RefreshBoardsAsync(refresh: true);
        boardPanel.Controls.Add(loadBoards);
        _boards.SelectedIndexChanged += (_, _) =>
        {
            if (!_loadingBoardChoices && _boards.SelectedItem is ArduinoBoard board)
            {
                _configuration = new ArduinoProjectConfiguration(board.Fqbn, board.Name);
                MarkDirty();
            }
        };

        var status = new StatusStrip();
        status.Items.AddRange([_status, _pathStatus]);
        var layout = new Panel { Dock = DockStyle.Fill };
        layout.Controls.Add(pages);
        layout.Controls.Add(status);
        layout.Controls.Add(commands);
        layout.Controls.Add(boardPanel);
        Controls.Add(layout);
    }

    private void OpenAiAssistant()
    {
        if (_configuration is null) { SetStatus("Wait for the Arduino project to finish loading before asking AI."); return; }
        var assistant = new ArduinoProjectAiAssistantDocument(_providerVault, _modelCatalog, _tasks, _projectDirectory,
            _configuration, GetCurrentSourceFiles, ApplyAiProposal, _report)
        {
            MdiParent = MdiParent
        };
        assistant.Show();
        assistant.Activate();
    }

    private IReadOnlyDictionary<string, string> GetCurrentSourceFiles() => _editors.ToDictionary(
        pair => Path.GetFileName(pair.Key), pair => pair.Value.Text, StringComparer.OrdinalIgnoreCase);

    private bool ApplyAiProposal(IReadOnlyDictionary<string, string> proposal, IReadOnlyDictionary<string, string> sourceSnapshot)
    {
        IReadOnlyDictionary<string, string> currentFiles = GetCurrentSourceFiles();
        if (currentFiles.Count != sourceSnapshot.Count || sourceSnapshot.Any(source =>
                !currentFiles.TryGetValue(source.Key, out string? current) || !string.Equals(current, source.Value, StringComparison.Ordinal)))
            return false;
        if (proposal.Count != _editors.Count) return false;
        foreach ((string path, FastColoredTextBox editor) in _editors)
        {
            if (!proposal.TryGetValue(Path.GetFileName(path), out string? contents)) return false;
            editor.Text = contents;
        }
        _dirty = true;
        UpdateTitle();
        SetStatus("Approved AI proposal applied. Review and compile the project, then save to keep the changes.");
        return true;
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
            foreach ((string path, string source) in loaded.Sources) AddEditor(path, source);
            _dirty = false;
            _ = _projectFiles.RefreshAsync(_lifetime.Token);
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
        if (_boards.SelectedItem is not ArduinoBoard selectedBoard) { SetStatus("Select a target board before saving."); return false; }
        var configuration = new ArduinoProjectConfiguration(selectedBoard.Fqbn, selectedBoard.Name);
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

    private async Task GenerateSharedCodeAsync()
    {
        if (!TryBeginOperation("Generating combined Arduino code...")) return;
        try
        {
            if (!await SaveProjectAsync()) return;
            (string SketchDirectory, string CombinedSource) generated = await _tasks.Enqueue("Generate Arduino combined code", async context =>
                await WriteMergedSketchAsync(_configuration!.BoardFqbn, context.CancellationToken).ConfigureAwait(false), _lifetime.Token);
            _combined.Text = generated.CombinedSource;
            _pages.SelectedIndex = 1;
            SetStatus($"Generated combined source and staged sketch in {generated.SketchDirectory}.");
        }
        catch (OperationCanceledException) { SetStatus("Combined-code generation cancelled."); }
        catch (Exception exception)
        {
            SetStatus("Could not generate combined Arduino code.");
            _report(exception, "Generate Arduino combined code");
        }
        finally { EndOperation(); }
    }

    private async Task<bool> CompileAsync()
    {
        if (!TryBeginOperation("Preparing Arduino compilation...")) return false;
        try { return await CompileCoreAsync(); }
        finally { EndOperation(); }
    }

    private async Task<bool> CompileCoreAsync()
    {
        if (!await SaveProjectAsync()) return false;
        try
        {
            SetStatus("Saving sections, generating the combined sketch, then compiling with Arduino CLI...");
            _output.Clear();
            _output.AppendText($"Starting Arduino CLI compile for {_configuration!.BoardName} ({_configuration.BoardFqbn})...{Environment.NewLine}");
            _pages.SelectedIndex = 2;
            ArduinoBuildArtifact build = await _tasks.Enqueue("Compile Arduino project", async context =>
            {
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string cliPath = _workspace.FindArduinoCli(settings)
                    ?? throw new FileNotFoundException("Arduino CLI was not found. Expected C:\\KatjeCompiler\\Libraries\\ArduinoData\\arduino-cli.exe or a supported Libraries\\ArduinoData location.");
                ArduinoProjectConfiguration configuration = _configuration!;
                (string SketchDirectory, string CombinedSource) sketch = await WriteMergedSketchAsync(configuration.BoardFqbn, context.CancellationToken).ConfigureAwait(false);
                string outputDirectory = Path.Combine(_projectDirectory, "bin", SafePathSegment(configuration.BoardFqbn));
                string buildDirectory = Path.Combine(_projectDirectory, "obj", "build", SafePathSegment(configuration.BoardFqbn));
                context.AddMessage("System", $"Compiling for {configuration.BoardName} ({configuration.BoardFqbn}) with Arduino CLI.");
                ArduinoCliResult result = await ArduinoProjectWorkspaceService.CompileAsync(cliPath, configuration.BoardFqbn, sketch.SketchDirectory,
                    outputDirectory, buildDirectory, context.CancellationToken, AppendBuildOutput).ConfigureAwait(false);
                ArduinoAssemblyResult? assembly = null;
                if (result.ExitCode == 0)
                {
                    string assemblyBuildDirectory = Path.Combine(_projectDirectory, "obj", "assembly-build", SafePathSegment(configuration.BoardFqbn));
                    string assemblyPath = Path.Combine(_projectDirectory, "obj", $"{_projectName}-{SafePathSegment(configuration.BoardFqbn)}.ino.s");
                    context.AddMessage("System", $"Generating board compiler assembly: {assemblyPath}");
                    assembly = await ArduinoProjectWorkspaceService.GenerateAssemblyAsync(cliPath, configuration.BoardFqbn,
                        sketch.SketchDirectory, SafePathSegment(_projectName), assemblyBuildDirectory, assemblyPath,
                        context.CancellationToken, AppendBuildOutput).ConfigureAwait(false);
                }
                return new ArduinoBuildArtifact(result, sketch.CombinedSource, assembly);
            }, _lifetime.Token);
            _combined.Text = build.CombinedSource;
            _assemblyOutput.Text = build.Assembly is { Succeeded: true } assembly
                ? assembly.AssemblySource
                : build.Assembly is { } failedAssembly
                    ? $"Assembly generation failed (exit code {failedAssembly.ExitCode}).{Environment.NewLine}{failedAssembly.StandardError}{failedAssembly.StandardOutput}"
                    : "Assembly was not generated because the Arduino firmware build failed.";
            if (build.Assembly is { Succeeded: true } generatedAssembly)
                AppendBuildOutput($"{Environment.NewLine}Arduino compilation succeeded. Assembly saved to {generatedAssembly.AssemblyPath}.{Environment.NewLine}");
            else if (build.Assembly is { } assemblyFailure)
                AppendBuildOutput($"{Environment.NewLine}Arduino compilation succeeded, but assembly generation failed (exit code {assemblyFailure.ExitCode}). See Assembly Output.{Environment.NewLine}");
            else
                AppendBuildOutput($"{Environment.NewLine}Arduino compilation succeeded.{Environment.NewLine}");
            _pages.SelectedIndex = 2;
            SetStatus(build.Assembly is { Succeeded: false }
                ? "Arduino compilation succeeded, but assembly generation failed; see Assembly Output."
                : "Arduino compilation and assembly generation succeeded.");
            return true;
        }
        catch (OperationCanceledException) { SetStatus("Arduino compilation cancelled."); return false; }
        catch (Exception exception)
        {
            string failureSummary = exception.Message.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? exception.Message;
            AppendBuildOutput($"{Environment.NewLine}Arduino compilation failed: {failureSummary}{Environment.NewLine}");
            _pages.SelectedIndex = 2;
            SetStatus("Arduino compilation failed; see Build Output.");
            _report(exception, "Compile Arduino project");
            return false;
        }
    }

    private async Task UploadAsync()
    {
        if (_ports.SelectedItem is not ArduinoPort port) { SetStatus("Detect and select a connected board port first."); return; }
        if (!TryBeginOperation($"Preparing to upload to {port.Address}...")) return;
        try
        {
            if (!await CompileCoreAsync()) return;
            SetStatus($"Uploading compiled firmware to {port.Address}...");
            ArduinoCliResult result = await _tasks.Enqueue("Upload Arduino project", async context =>
            {
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string cliPath = _workspace.FindArduinoCli(settings)
                    ?? throw new FileNotFoundException("Arduino CLI was not found. Expected C:\\KatjeCompiler\\Libraries\\ArduinoData\\arduino-cli.exe.");
                ArduinoProjectConfiguration configuration = _configuration!;
                string sketchDirectory = Path.Combine(_projectDirectory, "obj", "sketch", SafePathSegment(_projectName));
                string inputDirectory = Path.Combine(_projectDirectory, "bin", SafePathSegment(configuration.BoardFqbn));
                return await ArduinoProjectWorkspaceService.UploadAsync(cliPath, configuration.BoardFqbn, port.Address,
                    sketchDirectory, inputDirectory, context.CancellationToken, AppendBuildOutput).ConfigureAwait(false);
            }, _lifetime.Token);
            AppendBuildOutput($"{Environment.NewLine}Upload to {port.Address} succeeded.{Environment.NewLine}");
            _pages.SelectedIndex = 2;
            SetStatus($"Upload to {port.Address} succeeded.");
        }
        catch (OperationCanceledException) { SetStatus("Upload cancelled."); }
        catch (Exception exception)
        {
            string failureSummary = exception.Message.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? exception.Message;
            AppendBuildOutput($"{Environment.NewLine}Upload failed: {failureSummary}{Environment.NewLine}");
            _pages.SelectedIndex = 2;
            SetStatus("Upload failed; see Build Output.");
            _report(exception, "Upload Arduino project");
        }
        finally { EndOperation(); }
    }

    private bool TryBeginOperation(string description)
    {
        if (Interlocked.CompareExchange(ref _operationActive, 1, 0) != 0)
        {
            SetStatus("An Arduino build or upload is already in progress; wait for it to finish.");
            return false;
        }
        _saveCommand.Enabled = false;
        _compileCommand.Enabled = false;
        _uploadCommand.Enabled = false;
        _generateCommand.Enabled = false;
        _boards.Enabled = false;
        foreach (FastColoredTextBox editor in _editors.Values) editor.ReadOnly = true;
        SetStatus(description);
        return true;
    }

    private void EndOperation()
    {
        if (IsDisposed) return;
        foreach (FastColoredTextBox editor in _editors.Values) editor.ReadOnly = false;
        _saveCommand.Enabled = true;
        _compileCommand.Enabled = true;
        _uploadCommand.Enabled = true;
        _generateCommand.Enabled = true;
        _boards.Enabled = true;
        Volatile.Write(ref _operationActive, 0);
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

    private async Task RefreshBoardsAsync(bool refresh = false)
    {
        try
        {
            (IReadOnlyList<ArduinoBoard> Boards, bool CliAvailable) result = await _tasks.Enqueue("Load Arduino board choices", async context =>
            {
                IReadOnlyList<ArduinoManagedBoard> managedBoards = await _boardCatalog.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string? cliPath = _workspace.FindArduinoCli(settings);
                IReadOnlyList<ArduinoBoard> installedBoards = cliPath is null
                    ? []
                    : await _boardCache.LoadInstalledBoardsAsync(cliPath, refresh, context.CancellationToken).ConfigureAwait(false);
                ArduinoBoard? projectBoard = _configuration is null ? null : new ArduinoBoard(_configuration.BoardFqbn, _configuration.BoardName);
                return (ArduinoBoardListCache.Combine(installedBoards, managedBoards, projectBoard), cliPath is not null);
            }, _lifetime.Token);
            _helpPage.SetBoards(result.Boards, _configuration?.BoardFqbn);
            _loadingBoardChoices = true;
            try
            {
                _boards.BeginUpdate();
                _boards.Items.Clear();
                _boards.Items.AddRange(result.Boards.Cast<object>().ToArray());
                if (_configuration is not null)
                    _boards.SelectedItem = result.Boards.FirstOrDefault(board => board.Fqbn.Equals(_configuration.BoardFqbn, StringComparison.OrdinalIgnoreCase));
                if (_boards.SelectedIndex < 0 && result.Boards.Count > 0) _boards.SelectedIndex = 0;
            }
            finally
            {
                _boards.EndUpdate();
                _loadingBoardChoices = false;
            }
            SetStatus(result.CliAvailable
                ? $"Loaded {result.Boards.Count} board choices; installed definitions are cached until Refresh boards is used."
                : $"Loaded {result.Boards.Count} application and project choices; Arduino CLI is unavailable.");
        }
        catch (OperationCanceledException) { _loadingBoardChoices = false; }
        catch (Exception exception)
        {
            _loadingBoardChoices = false;
            SetStatus("Could not load Arduino board choices.");
            _report(exception, "Load Arduino board choices");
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
        if (_boards.SelectedItem is not ArduinoBoard selectedBoard) { SetStatus("Select a target board first."); return; }
        string[] parts = selectedBoard.Fqbn.Split(':');
        if (parts.Length < 2) { SetStatus("The selected board does not have a valid package definition."); return; }
        try
        {
            string packageId = $"{parts[0]}:{parts[1]}";
            SetStatus($"Installing Arduino board package {packageId}...");
            ArduinoCliResult result = await _tasks.Enqueue("Install Arduino board package", async context =>
            {
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string cliPath = _workspace.FindArduinoCli(settings)
                    ?? throw new FileNotFoundException("Arduino CLI was not found. Expected C:\\KatjeCompiler\\Libraries\\ArduinoData\\arduino-cli.exe.");
                return await ArduinoProjectWorkspaceService.InstallCoreAsync(cliPath, packageId, context.CancellationToken).ConfigureAwait(false);
            }, _lifetime.Token);
            _output.Text = result.CombinedOutput;
            _boardCache.Invalidate();
            SetStatus($"Installed board package {packageId}.");
            await RefreshBoardsAsync(refresh: true);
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

    private void AppendBuildOutput(string text)
    {
        if (IsDisposed || Disposing) return;
        if (InvokeRequired)
        {
            try { Invoke(() => AppendBuildOutput(text)); }
            catch (InvalidOperationException) when (IsDisposed || Disposing) { }
            return;
        }
        _output.AppendText(text);
        _output.SelectionStart = _output.TextLength;
        _output.ScrollToCaret();
    }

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
