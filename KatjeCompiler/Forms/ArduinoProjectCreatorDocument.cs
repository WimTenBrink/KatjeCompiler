namespace KatjeCompiler.Forms;

public sealed class ArduinoProjectCreatorDocument : Form
{
    private readonly BasicCompilerSettingsService _settings;
    private readonly AiTaskQueueService _tasks;
    private readonly ArduinoProjectWorkspaceService _workspace;
    private readonly ArduinoBoardManagerService _boardCatalog;
    private readonly ArduinoBoardListCache _boardCache;
    private readonly Action<string> _openProject;
    private readonly Action<Exception, string> _report;
    private readonly bool _showExistingProjects;
    private readonly TreeView _existingProjects = new() { Dock = DockStyle.Fill, HideSelection = false };
    private readonly Label _workspaceRoot = new() { AutoSize = true };
    private readonly Button _openSelectedProject = new() { Text = "Open selected project", AutoSize = true };
    private readonly CancellationTokenSource _lifetime = new();
    private readonly ArduinoProjectExamplesService _examples = new();
    private readonly ListBox _exampleList = new() { Dock = DockStyle.Fill, IntegralHeight = false, DisplayMember = nameof(ArduinoProjectExample.Name) };
    private readonly TextBox _exampleDescription = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, WordWrap = true, ScrollBars = ScrollBars.Vertical };
    private readonly FastColoredTextBox _exampleSource = new() { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false, ShowLineNumbers = true, Font = new Font("Consolas", 9F) };
    private readonly TextBox _name = new() { Dock = DockStyle.Top, PlaceholderText = "Project name" };
    private readonly ComboBox _board = new() { Width = 560, DropDownWidth = 760, DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = nameof(ArduinoBoard.DisplayName) };
    private readonly Button _refreshBoards = new() { Text = "Refresh boards", AutoSize = true };
    private readonly ToolStripStatusLabel _status = new("Choose the board FQBN for this project") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private ArduinoProjectExample? _selectedExample;
    private ArduinoProjectExample? _exampleForNewProject;
    private TabControl? _pages;
    private Button? _useExample;

    public ArduinoProjectCreatorDocument(BasicCompilerSettingsService settings, AiTaskQueueService tasks,
        string applicationDataDirectory, Action<string> openProject, Action<Exception, string> report,
        ArduinoBoardListCache boardCache, bool showExistingProjects = false)
    {
        _settings = settings;
        _tasks = tasks;
        _workspace = new ArduinoProjectWorkspaceService(applicationDataDirectory);
        _boardCatalog = new ArduinoBoardManagerService(applicationDataDirectory);
        _boardCache = boardCache;
        _openProject = openProject;
        _report = report;
        _showExistingProjects = showExistingProjects;
        Text = "New Arduino Board Project";
        Width = 980;
        Height = 700;
        MinimumSize = new Size(760, 560);

        _refreshBoards.Click += async (_, _) => await LoadBoardsAsync(refresh: true);

        _pages = new TabControl { Dock = DockStyle.Fill };
        TabControl pages = _pages;
        var projectPage = new TabPage("New Project");
        var layout = new TableLayoutPanel { Dock = DockStyle.Top, Padding = new Padding(16), ColumnCount = 1, RowCount = 8, AutoSize = true };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = "Project name", AutoSize = true });
        layout.Controls.Add(_name);
        layout.Controls.Add(new Label { Text = "Select a board by name; its FQBN and core are managed from the board definition.", AutoSize = true, Margin = new Padding(3, 10, 3, 3) });
        var boardRow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false };
        boardRow.Controls.Add(_board);
        boardRow.Controls.Add(_refreshBoards);
        var installCore = new Button { Text = "Install selected board core", AutoSize = true };
        installCore.Click += async (_, _) => await InstallCoreAsync();
        boardRow.Controls.Add(installCore);
        layout.Controls.Add(boardRow);
        var create = new Button { Text = "Create Arduino Project", AutoSize = true, Anchor = AnchorStyles.Right };
        create.Click += async (_, _) => await CreateProjectAsync(_exampleForNewProject);
        layout.Controls.Add(create);
        projectPage.Controls.Add(layout);

        var existingPage = new TabPage("Open Existing Project");
        var existingLayout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 3 };
        existingLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        existingLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        existingLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        existingLayout.Controls.Add(_workspaceRoot, 0, 0);
        existingLayout.Controls.Add(_existingProjects, 0, 1);
        var existingButtons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        var refreshProjects = new Button { Text = "Refresh projects", AutoSize = true };
        refreshProjects.Click += async (_, _) => await LoadExistingProjectsAsync();
        _openSelectedProject.Click += (_, _) => OpenSelectedProject();
        existingButtons.Controls.AddRange([_openSelectedProject, refreshProjects]);
        existingLayout.Controls.Add(existingButtons, 0, 2);
        existingPage.Controls.Add(existingLayout);
        _existingProjects.NodeMouseDoubleClick += (_, args) =>
        {
            if (args.Node?.Tag is string) { _existingProjects.SelectedNode = args.Node; OpenSelectedProject(); }
        };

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
        pages.TabPages.AddRange([projectPage, examplesPage, existingPage]);

        var status = new StatusStrip();
        status.Items.Add(_status);
        Controls.Add(pages);
        Controls.Add(status);
        AcceptButton = create;
        FormClosing += (_, _) => _lifetime.Cancel();
        FormClosed += (_, _) => _lifetime.Dispose();
        Shown += async (_, _) =>
        {
            await LoadBoardsAsync();
            if (_showExistingProjects)
            {
                pages.SelectedTab = existingPage;
                await LoadExistingProjectsAsync();
            }
        };
    }

    private async Task LoadBoardsAsync(bool refresh = false)
    {
        string? selectedFqbn = (_board.SelectedItem as ArduinoBoard)?.Fqbn;
        _refreshBoards.Enabled = false;
        _status.Text = refresh ? "Refreshing installed board definitions..." : "Loading board choices...";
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
                ArduinoManagedBoard[] exampleBoards = _examples.ListExamples()
                    .Select(example => new ArduinoManagedBoard(example.BoardName, example.BoardFqbn, "Other Boards")).ToArray();
                ArduinoBoard[] combined = ArduinoBoardListCache.Combine(installedBoards, managedBoards.Concat(exampleBoards).ToArray()).ToArray();
                return (combined, cliPath is not null);
            }, _lifetime.Token);
            _board.BeginUpdate();
            _board.Items.Clear();
            _board.Items.AddRange(result.Boards.Cast<object>().ToArray());
            _board.EndUpdate();
            if (!string.IsNullOrWhiteSpace(selectedFqbn))
                _board.SelectedItem = result.Boards.FirstOrDefault(board => board.Fqbn.Equals(selectedFqbn, StringComparison.OrdinalIgnoreCase));
            if (_board.SelectedIndex < 0 && result.Boards.Count > 0) _board.SelectedIndex = 0;
            _status.Text = result.CliAvailable
                ? $"Loaded {result.Boards.Count} board choices. Installed definitions are cached until Refresh boards is used."
                : $"Arduino CLI was not found; loaded {result.Boards.Count} application and example choices. A matching core is required to compile.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception)
        {
            _status.Text = "Could not load Arduino board choices; retry or check the Arduino CLI installation.";
            _report(exception, "Load Arduino board choices");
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
        if (_board.SelectedItem is not ArduinoBoard selectedBoard)
        {
            _status.Text = "Select a board from the dropdown first.";
            return;
        }
        string fqbn = selectedBoard.Fqbn;
        string boardName = selectedBoard.Name;
        if (example is not null && !example.BoardFqbn.Equals(fqbn, StringComparison.OrdinalIgnoreCase))
        {
            _status.Text = $"The selected example targets {example.BoardFqbn}. Select that board or create a blank project.";
            return;
        }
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

    private async Task LoadExistingProjectsAsync()
    {
        try
        {
            _status.Text = "Loading Arduino projects from the workspace...";
            (string Root, IReadOnlyList<string> Projects) result = await _tasks.Enqueue("Find Arduino projects", async context =>
            {
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string root = ArduinoProjectWorkspaceService.GetArduinoDirectory(settings);
                if (!Directory.Exists(root)) return (root, (IReadOnlyList<string>)[]);
                string[] projects = await Task.Run(() => Directory.EnumerateDirectories(root, "*", SearchOption.TopDirectoryOnly)
                    .Where(directory => File.Exists(ArduinoProjectWorkspaceService.GetConfigurationPath(directory)))
                    .OrderBy(directory => Path.GetFileName(directory), StringComparer.OrdinalIgnoreCase).ToArray(), context.CancellationToken)
                    .ConfigureAwait(false);
                return (root, (IReadOnlyList<string>)projects);
            }, _lifetime.Token);
            _workspaceRoot.Text = $"Arduino workspace: {result.Root}";
            _existingProjects.BeginUpdate();
            _existingProjects.Nodes.Clear();
            TreeNode rootNode = _existingProjects.Nodes.Add(result.Root);
            foreach (string project in result.Projects)
                rootNode.Nodes.Add(new TreeNode(Path.GetFileName(project)) { Tag = project });
            rootNode.Expand();
            _existingProjects.EndUpdate();
            _status.Text = result.Projects.Count == 0 ? $"No Arduino projects found under {result.Root}." : $"Found {result.Projects.Count} Arduino project(s). Select one to open.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception)
        {
            _status.Text = "Arduino projects could not be loaded.";
            _report(exception, "Find Arduino projects");
        }
    }

    private void OpenSelectedProject()
    {
        if (_existingProjects.SelectedNode?.Tag is not string projectDirectory)
        {
            _status.Text = "Select an Arduino project first.";
            return;
        }
        _openProject(projectDirectory);
        Close();
    }

    private async Task InstallCoreAsync()
    {
        if (_board.SelectedItem is not ArduinoBoard selectedBoard)
        { _status.Text = "Select a board from the dropdown first."; return; }
        string[] fqbnParts = selectedBoard.Fqbn.Split(':');
        if (fqbnParts.Length < 2) { _status.Text = "The selected board does not have a valid package definition."; return; }
        string packageId = $"{fqbnParts[0]}:{fqbnParts[1]}";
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
            _boardCache.Invalidate();
            _status.Text = $"Board package installed: {packageId}";
            if (!string.IsNullOrWhiteSpace(output)) Log.Information("Arduino core installation output: {Output}", output);
            await LoadBoardsAsync(refresh: true);
        }
        catch (OperationCanceledException) { _status.Text = "Board package installation cancelled."; }
        catch (Exception exception)
        {
            _status.Text = "Board package installation failed.";
            _report(exception, "Install Arduino board package");
        }
    }
}
