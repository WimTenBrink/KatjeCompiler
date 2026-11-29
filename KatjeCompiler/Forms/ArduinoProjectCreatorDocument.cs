namespace KatjeCompiler.Forms;

public sealed class ArduinoProjectCreatorDocument : Form
{
    private readonly BasicCompilerSettingsService _settings;
    private readonly AiTaskQueueService _tasks;
    private readonly ArduinoProjectWorkspaceService _workspace;
    private readonly ArduinoBoardManagerService _boardCatalog;
    private readonly Action<string> _openProject;
    private readonly Action<Exception, string> _report;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly ArduinoProjectExamplesService _examples = new();
    private readonly ListBox _exampleList = new() { Dock = DockStyle.Fill, IntegralHeight = false, DisplayMember = nameof(ArduinoProjectExample.Name) };
    private readonly TextBox _exampleDescription = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, WordWrap = true, ScrollBars = ScrollBars.Vertical };
    private readonly FastColoredTextBox _exampleSource = new() { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false, ShowLineNumbers = true, Font = new Font("Consolas", 9F) };
    private readonly TextBox _name = new() { Dock = DockStyle.Top, PlaceholderText = "Project name" };
    private readonly ComboBox _board = new() { Width = 560, DropDownWidth = 760, DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = nameof(ArduinoBoard.DisplayName) };
    private readonly Button _refreshBoards = new() { Text = "Refresh boards", AutoSize = true };
    private readonly TextBox _fqbn = new() { Dock = DockStyle.Top, PlaceholderText = "Board FQBN (for example rp2040:rp2040:rpipico)" };
    private readonly TextBox _boardName = new() { Dock = DockStyle.Top, PlaceholderText = "Board display name" };
    private readonly TextBox _package = new() { Dock = DockStyle.Top, PlaceholderText = "Board package ID, e.g. rp2040:rp2040" };
    private readonly ToolStripStatusLabel _status = new("Choose the board FQBN for this project") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private ArduinoProjectExample? _selectedExample;
    private ArduinoProjectExample? _exampleForNewProject;
    private TabControl? _pages;
    private Button? _useExample;

    public ArduinoProjectCreatorDocument(BasicCompilerSettingsService settings, AiTaskQueueService tasks,
        string applicationDataDirectory, Action<string> openProject, Action<Exception, string> report)
    {
        _settings = settings;
        _tasks = tasks;
        _workspace = new ArduinoProjectWorkspaceService(applicationDataDirectory);
        _boardCatalog = new ArduinoBoardManagerService(applicationDataDirectory);
        _openProject = openProject;
        _report = report;
        Text = "New Arduino Board Project";
        Width = 980;
        Height = 700;
        MinimumSize = new Size(760, 560);

        _board.SelectedIndexChanged += (_, _) =>
        {
            if (_board.SelectedItem is ArduinoBoard selected)
            {
                _fqbn.Text = selected.Fqbn;
                _boardName.Text = selected.Name;
                string[] parts = selected.Fqbn.Split(':');
                _package.Text = parts.Length >= 2 ? $"{parts[0]}:{parts[1]}" : string.Empty;
            }
        };
        _refreshBoards.Click += async (_, _) => await LoadBoardsAsync();

        _pages = new TabControl { Dock = DockStyle.Fill };
        TabControl pages = _pages;
        var projectPage = new TabPage("New Project");
        var layout = new TableLayoutPanel { Dock = DockStyle.Top, Padding = new Padding(16), ColumnCount = 1, RowCount = 11, AutoSize = true };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = "Project name", AutoSize = true });
        layout.Controls.Add(_name);
        layout.Controls.Add(new Label { Text = "Boards from installed packages and the application catalog", AutoSize = true, Margin = new Padding(3, 10, 3, 3) });
        var boardRow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false };
        boardRow.Controls.Add(_board);
        boardRow.Controls.Add(_refreshBoards);
        layout.Controls.Add(boardRow);
        layout.Controls.Add(new Label { Text = "Board FQBN (editable; enter one manually if it is not listed)", AutoSize = true, Margin = new Padding(3, 10, 3, 3) });
        layout.Controls.Add(_fqbn);
        layout.Controls.Add(_boardName);
        var packageRow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false };
        packageRow.Controls.Add(_package);
        var installCore = new Button { Text = "Install board package", AutoSize = true };
        installCore.Click += async (_, _) => await InstallCoreAsync();
        packageRow.Controls.Add(installCore);
        layout.Controls.Add(packageRow);
        var create = new Button { Text = "Create Arduino Project", AutoSize = true, Anchor = AnchorStyles.Right };
        create.Click += async (_, _) => await CreateProjectAsync(_exampleForNewProject);
        layout.Controls.Add(create);
        projectPage.Controls.Add(layout);

        var examplesPage = new TabPage("Examples");
        var examplesLayout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 2, RowCount = 2 };
        examplesLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
        examplesLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
        examplesLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        examplesLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        examplesLayout.Controls.Add(new Label { Text = "Board example", AutoSize = true }, 0, 0);
        examplesLayout.Controls.Add(_exampleList, 0, 1);
        var exampleDetails = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        exampleDetails.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        exampleDetails.RowStyles.Add(new RowStyle(SizeType.Percent, 22));
        exampleDetails.RowStyles.Add(new RowStyle(SizeType.Percent, 78));
        exampleDetails.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        exampleDetails.Controls.Add(new Label { Text = "Description", AutoSize = true }, 0, 0);
        exampleDetails.Controls.Add(_exampleDescription, 0, 1);
        exampleDetails.Controls.Add(_exampleSource, 0, 2);
        var exampleActions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = true };
        var openExample = new Button { Text = "Open example project", AutoSize = true, Enabled = false };
        openExample.Click += async (_, _) => await OpenSelectedExampleAsync();
        _useExample = new Button { Text = "Use example in a new project", AutoSize = true, Enabled = false };
        _useExample.Click += (_, _) => UseSelectedExample();
        exampleActions.Controls.AddRange([openExample, _useExample]);
        exampleDetails.Controls.Add(exampleActions, 0, 3);
        examplesLayout.Controls.Add(exampleDetails, 1, 1);
        examplesPage.Controls.Add(examplesLayout);
        foreach (ArduinoProjectExample example in _examples.ListExamples()) _exampleList.Items.Add(example);
        _exampleList.SelectedIndexChanged += (_, _) => SelectExample(openExample);
        if (_exampleList.Items.Count > 0) _exampleList.SelectedIndex = 0;
        pages.TabPages.AddRange([projectPage, examplesPage]);

        var status = new StatusStrip();
        status.Items.Add(_status);
        Controls.Add(pages);
        Controls.Add(status);
        AcceptButton = create;
        FormClosing += (_, _) => _lifetime.Cancel();
        FormClosed += (_, _) => _lifetime.Dispose();
        Shown += async (_, _) => await LoadBoardsAsync();
    }

    private async Task LoadBoardsAsync()
    {
        string? selectedFqbn = (_board.SelectedItem as ArduinoBoard)?.Fqbn;
        _refreshBoards.Enabled = false;
        _status.Text = "Loading installed and application-managed board choices...";
        try
        {
            (IReadOnlyList<ArduinoBoard> Boards, bool CliAvailable) result = await _tasks.Enqueue("Load Arduino board definitions", async context =>
            {
                IReadOnlyList<ArduinoManagedBoard> managedBoards = await _boardCatalog.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string? cliPath = _workspace.FindArduinoCli(settings);
                IReadOnlyList<ArduinoBoard> installedBoards = cliPath is null
                    ? []
                    : await ArduinoProjectWorkspaceService.ListBoardsAsync(cliPath, context.CancellationToken).ConfigureAwait(false);
                ArduinoBoard[] combined = installedBoards
                    .Concat(managedBoards.Select(board => new ArduinoBoard(board.Fqbn, board.Name)))
                    .GroupBy(board => board.Fqbn, StringComparer.OrdinalIgnoreCase)
                    .Select(group => group.First())
                    .OrderBy(board => board.Name, StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                return (combined, cliPath is not null);
            }, _lifetime.Token);
            IReadOnlyList<ArduinoBoard> boards = result.Boards;
            _board.BeginUpdate();
            _board.Items.Clear();
            _board.Items.AddRange(boards.Cast<object>().ToArray());
            _board.EndUpdate();
            if (!string.IsNullOrWhiteSpace(selectedFqbn))
                _board.SelectedItem = boards.FirstOrDefault(board => board.Fqbn.Equals(selectedFqbn, StringComparison.OrdinalIgnoreCase));
            _status.Text = result.CliAvailable
                ? $"Loaded {boards.Count} board choice(s) from installed packages and the application catalog."
                : $"Arduino CLI was not found; loaded {boards.Count} board choice(s) from the application catalog. Install a matching core to compile.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception)
        {
            _status.Text = "Could not load Arduino board definitions; enter an FQBN manually or retry.";
            _report(exception, "Load Arduino board definitions");
        }
        finally
        {
            if (!IsDisposed) _refreshBoards.Enabled = true;
        }
    }

    private void SelectExample(Button openExample)
    {
        _selectedExample = _exampleList.SelectedItem as ArduinoProjectExample;
        openExample.Enabled = _selectedExample is not null;
        if (_useExample is not null) _useExample.Enabled = _selectedExample is not null;
        if (_selectedExample is null)
        {
            _exampleDescription.Clear();
            _exampleSource.Clear();
            return;
        }
        _exampleDescription.Text = $"Board: {_selectedExample.BoardName}\r\nFQBN: {_selectedExample.BoardFqbn}\r\n\r\n{_selectedExample.Description}";
        _exampleSource.Text = _selectedExample.Preview;
        LanguageEditorStyling.Apply(_exampleSource, CompilerCore.GetLanguage(".c"), ignoreCase: false);
    }

    private void UseSelectedExample()
    {
        if (_selectedExample is null || _pages is null) return;
        _exampleForNewProject = _selectedExample;
        if (string.IsNullOrWhiteSpace(_name.Text) || _name.Text.StartsWith("Example-", StringComparison.OrdinalIgnoreCase))
            _name.Text = _selectedExample.SuggestedProjectName;
        _fqbn.Text = _selectedExample.BoardFqbn;
        _boardName.Text = _selectedExample.BoardName;
        string[] package = _selectedExample.BoardFqbn.Split(':');
        _package.Text = package.Length >= 2 ? $"{package[0]}:{package[1]}" : string.Empty;
        _board.SelectedItem = _board.Items.Cast<ArduinoBoard>()
            .FirstOrDefault(board => board.Fqbn.Equals(_selectedExample.BoardFqbn, StringComparison.OrdinalIgnoreCase));
        _pages.SelectedIndex = 0;
        _status.Text = $"Ready to create a project from '{_selectedExample.Name}'. Choose a project name if desired, then create it.";
    }

    private async Task OpenSelectedExampleAsync()
    {
        if (_selectedExample is null) return;
        ArduinoProjectExample example = _selectedExample;
        try
        {
            _status.Text = $"Opening {example.Name}...";
            string projectDirectory = await _tasks.Enqueue($"Open Arduino example: {example.Name}", async context =>
            {
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string path = Path.Combine(ArduinoProjectWorkspaceService.GetArduinoDirectory(settings), example.SuggestedProjectName);
                if (Directory.Exists(path))
                {
                    _ = await ArduinoProjectWorkspaceService.LoadConfigurationAsync(path, context.CancellationToken).ConfigureAwait(false);
                    return path;
                }
                return await _workspace.CreateProjectAsync(settings, example.SuggestedProjectName, example.BoardFqbn,
                    example.BoardName, context.CancellationToken, example.SourceFiles).ConfigureAwait(false);
            }, _lifetime.Token);
            _openProject(projectDirectory);
            Close();
        }
        catch (OperationCanceledException) { _status.Text = "Opening example cancelled."; }
        catch (Exception exception)
        {
            _status.Text = "Arduino example could not be opened.";
            _report(exception, $"Open Arduino example: {example.Name}");
        }
    }

    private async Task CreateProjectAsync(ArduinoProjectExample? example = null)
    {
        string projectName;
        try { projectName = BasicProjectWorkspaceService.ValidateProjectName(_name.Text); }
        catch (ArgumentException exception) { _status.Text = exception.Message; return; }
        string fqbn = _fqbn.Text.Trim();
        if (example is not null && !example.BoardFqbn.Equals(fqbn, StringComparison.OrdinalIgnoreCase))
        {
            _status.Text = $"The selected example targets {example.BoardFqbn}. Re-select the example board or create a blank project for {fqbn}.";
            return;
        }
        string boardName = string.IsNullOrWhiteSpace(_boardName.Text) ? fqbn : _boardName.Text.Trim();
        try
        {
            _status.Text = "Creating Arduino project...";
            string projectDirectory = await _tasks.Enqueue("Create Arduino board project", async context =>
            {
                context.AddMessage("System", $"Creating '{projectName}' for board {fqbn}.");
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                return await _workspace.CreateProjectAsync(settings, projectName, fqbn, boardName, context.CancellationToken,
                    example?.SourceFiles).ConfigureAwait(false);
            }, _lifetime.Token);
            _openProject(projectDirectory);
            Close();
        }
        catch (OperationCanceledException) { _status.Text = "Project creation cancelled."; }
        catch (Exception exception)
        {
            _status.Text = "Arduino project could not be created.";
            _report(exception, "Create Arduino board project");
        }
    }

    private async Task InstallCoreAsync()
    {
        string packageId = _package.Text.Trim();
        if (string.IsNullOrWhiteSpace(packageId)) { _status.Text = "Enter a board package ID first."; return; }
        try
        {
            _status.Text = $"Installing board package {packageId}...";
            string output = await _tasks.Enqueue("Install Arduino board package", async context =>
            {
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string cliPath = _workspace.FindArduinoCli(settings)
                    ?? throw new FileNotFoundException("Arduino CLI was not found. Install it under Libraries\\ArduinoData or check the IDE data folder.");
                ArduinoCliResult result = await ArduinoProjectWorkspaceService.InstallCoreAsync(cliPath, packageId, context.CancellationToken).ConfigureAwait(false);
                return result.CombinedOutput;
            }, _lifetime.Token);
            _status.Text = $"Board package installed: {packageId}";
            if (!string.IsNullOrWhiteSpace(output)) Log.Information("Arduino core installation output: {Output}", output);
        }
        catch (OperationCanceledException) { _status.Text = "Board package installation cancelled."; }
        catch (Exception exception)
        {
            _status.Text = "Board package installation failed.";
            _report(exception, "Install Arduino board package");
        }
    }
}
