namespace KatjeCompiler.Forms;

public sealed class BasicProjectDocument : Form
{
    private readonly BasicCompilerSettingsService _settings;
    private readonly AiTaskQueueService _tasks;
    private readonly Action<Exception, string> _report;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly BasicProjectWorkspaceService _workspace = new();
    private readonly BasicProjectExamplesService _examples;
    private readonly Action<string, string?> _openProject;
    private readonly ProjectSetupPage _setupPage = new(showSaveButton: false);
    private readonly TextBox _name = new() { Dock = DockStyle.Top, PlaceholderText = "Project name (used for the folder and source file)" };
    private readonly TextBox _aiPrompt = new() { Dock = DockStyle.Top, Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, WordWrap = true, Height = 96, PlaceholderText = "Optional: describe the program you want AI to create." };
    private readonly ComboBox _language = new() { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = nameof(LanguageChoice.Label) };
    private readonly ComboBox _examplesLanguage = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = nameof(LanguageChoice.Label) };
    private readonly ListBox _exampleList = new() { Dock = DockStyle.Fill, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawVariable };
    private readonly TextBox _exampleDescription = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, WordWrap = true, ScrollBars = ScrollBars.Vertical };
    private readonly FastColoredTextBox _exampleSource = new() { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false, ShowLineNumbers = true, Font = new Font("Consolas", 9F) };
    private IReadOnlyList<LanguageCodeExample> _availableExamples = [];
    private LanguageCodeExample? _selectedExample;
    private bool _syncingExampleLanguage;
    private sealed record LanguageChoice(ILanguageCore Core, string Label);
    private readonly ComboBox _target = new() { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Label _root = new() { AutoSize = true };
    private readonly TreeView _existingProjects = new() { Dock = DockStyle.Fill, HideSelection = false };
    private readonly Button _openSelectedProject = new() { Text = "Open selected project", AutoSize = true };
    private readonly ToolStripStatusLabel _status = new("Enter a project name") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };

    public BasicProjectDocument(BasicCompilerSettingsService settings, BasicProjectExamplesService examples, AiTaskQueueService tasks,
        Action<string, string?> openProject, Action<Exception, string> report, bool showExistingProjects = false)
    {
        _settings = settings;
        _examples = examples;
        _tasks = tasks;
        _openProject = openProject;
        _report = report;
        Text = "New Programming Project";
        LanguageChoice[] languageChoices = CompilerCore.Languages
            .OrderBy(core => core.Name, StringComparer.OrdinalIgnoreCase)
            .Select(core => new LanguageChoice(core, $"{core.Name} ({core.SourceExtensions.First()})"))
            .ToArray();
        _language.Items.AddRange(languageChoices);
        _language.SelectedIndex = Array.FindIndex(languageChoices, choice => choice.Core.Id == "basic");
        _examplesLanguage.Items.AddRange(languageChoices);
        _examplesLanguage.SelectedIndex = _language.SelectedIndex;
        _language.SelectedIndexChanged += (_, _) => SynchronizeExampleLanguage(fromExamplesPage: false);
        _examplesLanguage.SelectedIndexChanged += (_, _) => SynchronizeExampleLanguage(fromExamplesPage: true);
        _exampleList.SelectedIndexChanged += (_, _) => SelectExample();
        _exampleList.DrawItem += DrawExampleItem;
        _exampleList.MeasureItem += MeasureExampleItem;
        _exampleList.SizeChanged += (_, _) => _exampleList.Refresh();
        _target.Items.AddRange(["Windows", "Linux"]);
        _target.SelectedItem = "Windows";
        Width = 760;
        Height = 560;
        MinimumSize = new Size(600, 460);

        var pages = new TabControl { Dock = DockStyle.Fill };
        var projectPage = new TabPage("Project");
        var layout = new TableLayoutPanel { Dock = DockStyle.Top, Padding = new Padding(16), ColumnCount = 1, RowCount = 10, AutoSize = true };
        layout.Controls.Add(new Label { Text = "Project name (this becomes the folder and source filename):", AutoSize = true, Margin = new Padding(3, 8, 3, 4) });
        layout.Controls.Add(_name);
        layout.Controls.Add(new Label { Text = "Source language", AutoSize = true, Margin = new Padding(3, 8, 3, 4) });
        layout.Controls.Add(_language);
        layout.Controls.Add(new Label { Text = "Build target", AutoSize = true, Margin = new Padding(3, 8, 3, 4) });
        layout.Controls.Add(_target);
        layout.Controls.Add(new Label { Text = "Optional AI prompt (leave blank to create an empty source file):", AutoSize = true, Margin = new Padding(3, 8, 3, 4) });
        layout.Controls.Add(_aiPrompt);
        layout.Controls.Add(_root);
        var create = new Button { Text = "Create Project", AutoSize = true };
        create.Click += async (_, _) => await CreateProjectAsync();
        layout.Controls.Add(create);
        projectPage.Controls.Add(layout);
        var examplesPage = new TabPage("Examples");
        var examplesLayout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 2, RowCount = 2 };
        examplesLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        examplesLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
        examplesLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        examplesLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        examplesLayout.Controls.Add(new Label { Text = "Language", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        examplesLayout.Controls.Add(_examplesLanguage, 1, 0);
        examplesLayout.Controls.Add(_exampleList, 0, 1);
        var exampleDetails = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        exampleDetails.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        exampleDetails.RowStyles.Add(new RowStyle(SizeType.Percent, 28));
        exampleDetails.RowStyles.Add(new RowStyle(SizeType.Percent, 72));
        exampleDetails.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        exampleDetails.Controls.Add(new Label { Text = "Description", AutoSize = true }, 0, 0);
        exampleDetails.Controls.Add(_exampleDescription, 0, 1);
        exampleDetails.Controls.Add(_exampleSource, 0, 2);
        var exampleActions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        var useExample = new Button { Text = "Use selected example on Project page", AutoSize = true };
        useExample.Click += (_, _) => pages.SelectedTab = projectPage;
        var openRuntimeExample = new Button { Text = "Open example project", AutoSize = true, Enabled = false };
        openRuntimeExample.Click += async (_, _) => await CreateProjectAsync(openRuntimeExample: true);
        _exampleList.SelectedIndexChanged += (_, _) => openRuntimeExample.Enabled = _selectedExample?.RuntimeCoreId is not null;
        exampleActions.Controls.AddRange([useExample, openRuntimeExample]);
        exampleDetails.Controls.Add(exampleActions, 0, 3);
        examplesLayout.Controls.Add(exampleDetails, 1, 1);
        examplesPage.Controls.Add(examplesLayout);
        var existingPage = new TabPage("Open Existing Project");
        var existingLayout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 2 };
        existingLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        existingLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        existingLayout.Controls.Add(_existingProjects, 0, 0);
        var existingButtons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        var refreshProjects = new Button { Text = "Refresh projects", AutoSize = true };
        refreshProjects.Click += async (_, _) => await LoadExistingProjectsAsync();
        _openSelectedProject.Click += (_, _) => OpenSelectedProject();
        existingButtons.Controls.AddRange([_openSelectedProject, refreshProjects]);
        existingLayout.Controls.Add(existingButtons, 0, 1);
        existingPage.Controls.Add(existingLayout);
        _existingProjects.NodeMouseDoubleClick += (_, args) =>
        {
            if (args.Node?.Tag is string) { _existingProjects.SelectedNode = args.Node; OpenSelectedProject(); }
        };
        var structurePage = new TabPage("Workspace layout");
        structurePage.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(18),
            Text = "<root>\\<language>\\<project name>\\src\\<project name>.<language extension>\r\n<root>\\<language>\\<project name>\\obj\\intermediate files\r\n<root>\\<language>\\<project name>\\bin\\executable\r\n<root>\\<language>\\<project name>\\backups\\<project name>-<timestamp>.bak\r\n\r\nFor example: C:\\KatjeCompiler\\Pascal\\Example\\src\\Example.pas. Source backups are created every five minutes while the program has unsaved edits, and before replacing an existing source file."
        });
        pages.TabPages.AddRange([projectPage, _setupPage, examplesPage, existingPage, structurePage]);
        var status = new StatusStrip();
        status.Items.Add(_status);
        Controls.Add(pages);
        Controls.Add(status);
        Shown += async (_, _) =>
        {
            await LoadRootAsync();
            await LoadExamplesAsync();
            if (showExistingProjects)
            {
                pages.SelectedTab = existingPage;
                await LoadExistingProjectsAsync();
            }
        };
        FormClosing += (_, _) => _lifetime.Cancel();
        FormClosed += (_, _) => _lifetime.Dispose();
    }

    private async Task LoadRootAsync()
    {
        try
        {
            BasicCompilerSettings settings = await _tasks.Enqueue("Load KatjeCompiler project settings",
                context => _settings.LoadAsync(context.CancellationToken), _lifetime.Token);
            _root.Text = $"Workspace root: {BasicProjectWorkspaceService.GetRootDirectory(settings)}";
            _target.SelectedItem = settings.DefaultTargetPlatform is "Linux" ? "Linux" : "Windows";
        }
        catch (OperationCanceledException) { }
        catch (Exception exception) { _report(exception, "Load KatjeCompiler project settings"); }
    }

    private async Task LoadExistingProjectsAsync()
    {
        try
        {
            _status.Text = "Loading existing projects...";
            IReadOnlyList<ExistingProject> projects = await _tasks.Enqueue("Find existing programming projects", async context =>
            {
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                return await _workspace.ListProjectsAsync(settings, context.CancellationToken).ConfigureAwait(false);
            }, _lifetime.Token);
            _existingProjects.BeginUpdate();
            _existingProjects.Nodes.Clear();
            foreach (IGrouping<string, ExistingProject> group in projects.GroupBy(project => project.Language, StringComparer.OrdinalIgnoreCase))
            {
                TreeNode languageNode = _existingProjects.Nodes.Add(group.Key);
                foreach (ExistingProject project in group)
                {
                    string label = $"{project.Name} ({Path.GetExtension(project.SourcePath)})";
                    languageNode.Nodes.Add(new TreeNode(label) { Tag = project.SourcePath });
                }
                languageNode.Expand();
            }
            _existingProjects.EndUpdate();
            _status.Text = projects.Count == 0 ? "No supported projects found in the workspace." : $"Found {projects.Count} project(s). Select one to open.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception)
        {
            _status.Text = "Existing projects could not be loaded.";
            _report(exception, "Find existing programming projects");
        }
    }

    private void OpenSelectedProject()
    {
        if (_existingProjects.SelectedNode?.Tag is not string sourcePath)
        {
            _status.Text = "Select a project source file first.";
            return;
        }
        _openProject(sourcePath, null);
        Close();
    }

    private async Task LoadExamplesAsync()
    {
        try
        {
            IReadOnlyList<LanguageCodeExample> examples = await _tasks.Enqueue("Load language code examples",
                context => _examples.LoadAsync(context.CancellationToken), _lifetime.Token);
            _availableExamples = examples;
            RefreshExampleList();
            _status.Text = $"Loaded {examples.Count} language example(s).";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception)
        {
            _status.Text = "Language examples could not be loaded.";
            _report(exception, "Load language code examples");
        }
    }

    private void SynchronizeExampleLanguage(bool fromExamplesPage)
    {
        if (_syncingExampleLanguage) return;
        _syncingExampleLanguage = true;
        try
        {
            ComboBox source = fromExamplesPage ? _examplesLanguage : _language;
            ComboBox destination = fromExamplesPage ? _language : _examplesLanguage;
            if (source.SelectedItem is LanguageChoice choice)
                destination.SelectedIndex = Array.FindIndex(destination.Items.Cast<LanguageChoice>().ToArray(), item => item.Core.Id == choice.Core.Id);
            if (_selectedExample is not null &&
                !string.Equals(_selectedExample.LanguageId, (source.SelectedItem as LanguageChoice)?.Core.Id, StringComparison.OrdinalIgnoreCase))
            {
                _selectedExample = null;
                _exampleDescription.Clear();
                _exampleSource.Clear();
            }
            RefreshExampleList();
        }
        finally { _syncingExampleLanguage = false; }
    }

    private void RefreshExampleList()
    {
        string? languageId = (_examplesLanguage.SelectedItem as LanguageChoice)?.Core.Id;
        _exampleList.BeginUpdate();
        _exampleList.Items.Clear();
        foreach (LanguageCodeExample example in _availableExamples.Where(example =>
            string.Equals(example.LanguageId, languageId, StringComparison.OrdinalIgnoreCase)))
            _exampleList.Items.Add(example);
        _exampleList.EndUpdate();
        if (_selectedExample is not null)
        {
            int selectedIndex = _exampleList.Items.Cast<LanguageCodeExample>().ToList().FindIndex(example =>
                string.Equals(example.Name, _selectedExample.Name, StringComparison.OrdinalIgnoreCase));
            if (selectedIndex >= 0) _exampleList.SelectedIndex = selectedIndex;
        }
    }

    private void MeasureExampleItem(object? sender, MeasureItemEventArgs args)
    {
        if (args.Index < 0 || args.Index >= _exampleList.Items.Count || _exampleList.Items[args.Index] is not LanguageCodeExample example)
        {
            args.ItemHeight = _exampleList.Font.Height * 3;
            return;
        }

        int width = Math.Max(20, _exampleList.ClientSize.Width - 10);
        using var nameFont = new Font(_exampleList.Font, FontStyle.Bold);
        Size nameSize = TextRenderer.MeasureText(example.Name, nameFont, new Size(width, int.MaxValue),
            TextFormatFlags.Left | TextFormatFlags.WordBreak);
        Size descriptionSize = TextRenderer.MeasureText(example.Description, _exampleList.Font, new Size(width, int.MaxValue),
            TextFormatFlags.Left | TextFormatFlags.WordBreak);
        args.ItemHeight = Math.Max(_exampleList.Font.Height * 4, nameSize.Height + descriptionSize.Height + 8);
    }

    private static string NormalizeSourceLineBreaks(string source) => source
        .Replace("\r\n", "\n", StringComparison.Ordinal)
        .Replace('\r', '\n')
        .Replace("\n", Environment.NewLine, StringComparison.Ordinal);

    private void DrawExampleItem(object? sender, DrawItemEventArgs args)
    {
        if (args.Index < 0 || args.Index >= _exampleList.Items.Count || _exampleList.Items[args.Index] is not LanguageCodeExample example) return;
        args.DrawBackground();
        int width = Math.Max(20, args.Bounds.Width - 10);
        using var nameFont = new Font(_exampleList.Font, FontStyle.Bold);
        Size nameSize = TextRenderer.MeasureText(example.Name, nameFont, new Size(width, int.MaxValue),
            TextFormatFlags.Left | TextFormatFlags.WordBreak);
        Rectangle nameBounds = new(args.Bounds.X + 5, args.Bounds.Y + 3, width, nameSize.Height);
        Rectangle descriptionBounds = new(args.Bounds.X + 5, nameBounds.Bottom + 2, width, Math.Max(1, args.Bounds.Bottom - nameBounds.Bottom - 5));
        TextRenderer.DrawText(args.Graphics, example.Name, nameFont, nameBounds, args.ForeColor,
            TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(args.Graphics, example.Description, _exampleList.Font, descriptionBounds, args.ForeColor,
            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
        args.DrawFocusRectangle();
    }

    private void SelectExample()
    {
        if (_exampleList.SelectedItem is not LanguageCodeExample example) return;
        _selectedExample = example;
        _exampleDescription.Text = example.Description;
        _exampleSource.Text = NormalizeSourceLineBreaks(example.Source);
        LanguageChoice? language = _language.SelectedItem as LanguageChoice;
        if (language is not null)
            LanguageEditorStyling.Apply(_exampleSource, language.Core, ignoreCase: false);
        if (example.RuntimeCoreId is not null)
            _name.Text = RuntimeExampleProjectName(example.LanguageId, example.RuntimeCoreId);
        if (_language.SelectedItem is LanguageChoice current &&
            !string.Equals(current.Core.Id, example.LanguageId, StringComparison.OrdinalIgnoreCase))
        {
            LanguageChoice? matching = _language.Items.Cast<LanguageChoice>()
                .FirstOrDefault(choice => string.Equals(choice.Core.Id, example.LanguageId, StringComparison.OrdinalIgnoreCase));
            if (matching is not null)
            {
                _syncingExampleLanguage = true;
                _language.SelectedItem = matching;
                _syncingExampleLanguage = false;
                LanguageEditorStyling.Apply(_exampleSource, matching.Core, ignoreCase: false);
            }
        }
    }

    private static string RuntimeExampleProjectName(string languageId, string runtimeCoreId) =>
        $"Example-{languageId}-{runtimeCoreId}";

    private async Task CreateProjectAsync(bool openRuntimeExample = false)
    {
        LanguageCodeExample? selectedExample = _selectedExample;
        if (openRuntimeExample && selectedExample?.RuntimeCoreId is null)
        {
            _status.Text = "Select a runtime example first.";
            return;
        }
        string requestedName = openRuntimeExample && selectedExample is not null
            ? RuntimeExampleProjectName(selectedExample.LanguageId, selectedExample.RuntimeCoreId!)
            : _name.Text;
        string name;
        try { name = BasicProjectWorkspaceService.ValidateProjectName(requestedName); }
        catch (ArgumentException exception) { _status.Text = exception.Message; return; }
        if (_language.SelectedItem is not LanguageChoice choice) { _status.Text = "Select a supported source language."; return; }
        string extension = choice.Core.SourceExtensions.First();
        string targetPlatform = _target.SelectedItem as string ?? "Windows";
        KatjeCompilerProjectConfiguration configuration = _setupPage.CreateConfiguration(targetPlatform);
        selectedExample = selectedExample is { } example &&
            string.Equals(example.LanguageId, choice.Core.Id, StringComparison.OrdinalIgnoreCase) ? example : null;
        try
        {
            _status.Text = "Creating project workspace...";
            string sourcePath = await _tasks.Enqueue("Create programming project", async context =>
            {
                context.AddMessage("System", $"Creating {extension} project '{name}' with source, object, binary and backup folders.");
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                return await _workspace.CreateProjectAsync(settings, name, extension, configuration, context.CancellationToken,
                    selectedExample?.Source).ConfigureAwait(false);
            }, _lifetime.Token);
            _openProject(sourcePath, string.IsNullOrWhiteSpace(_aiPrompt.Text) ? null : _aiPrompt.Text.Trim());
            Close();
        }
        catch (OperationCanceledException) { _status.Text = "Project creation cancelled."; }
        catch (Exception exception)
        {
            _status.Text = "Project could not be created.";
            _report(exception, "Create KatjeCompiler project");
        }
    }
}
