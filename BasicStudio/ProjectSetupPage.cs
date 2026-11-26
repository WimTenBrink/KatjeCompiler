namespace Browser;

public sealed class ProjectSetupPage : TabPage
{
    private readonly DataGridView _cores = new()
    {
        Dock = DockStyle.Fill,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        MultiSelect = false,
        RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect
    };
    private readonly ComboBox _resolution = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
    private readonly NumericUpDown _screenWidth = new() { Minimum = 1, Maximum = 8192, Value = 640, Width = 120 };
    private readonly NumericUpDown _screenHeight = new() { Minimum = 1, Maximum = 8192, Value = 480, Width = 120 };
    private readonly TextBox _sqliteAmalgamationPath = new() { Dock = DockStyle.Fill, PlaceholderText = "Path to the official sqlite3.c amalgamation" };
    private readonly Button _save = new() { Text = "Save Setup", AutoSize = true };
    private string? _languageId;
    private IReadOnlySet<string> _supportedRuntimeCoreIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private static readonly string[] Resolutions = ["320 x 200", "640 x 480", "800 x 600", "1024 x 768", "1280 x 720", "1920 x 1080", "Custom"];

    public ProjectSetupPage(bool showSaveButton = true) : base("Setup")
    {
        _save.Visible = showSaveButton;
        _cores.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Enabled", HeaderText = "Include", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
        _cores.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Runtime library", ReadOnly = true, FillWeight = 22, SortMode = DataGridViewColumnSortMode.Automatic });
        _cores.Columns.Add(new DataGridViewTextBoxColumn { Name = "Description", HeaderText = "Description", ReadOnly = true, FillWeight = 66, SortMode = DataGridViewColumnSortMode.Automatic });
        _cores.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_cores.IsCurrentCellDirty) _cores.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _save.Click += (_, _) => SaveRequested?.Invoke(this, EventArgs.Empty);
        foreach (RuntimeCoreDefinition core in CompilerCore.RuntimeCoreDefinitions.OrderBy(core => core.Name, StringComparer.OrdinalIgnoreCase))
        {
            int row = _cores.Rows.Add(CompilerCore.DefaultRuntimeCoreIds.Contains(core.Id, StringComparer.OrdinalIgnoreCase), core.Name, core.Description);
            _cores.Rows[row].Tag = core;
        }
        _resolution.Items.AddRange(Resolutions);
        _resolution.SelectedItem = "640 x 480";
        _resolution.SelectedIndexChanged += (_, _) => UpdateCustomResolutionState();
        UpdateCustomResolutionState();

        var resolutionControls = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
        resolutionControls.Controls.AddRange([_resolution, new Label { Text = "Width", AutoSize = true, Margin = new Padding(10, 7, 2, 0) }, _screenWidth,
            new Label { Text = "Height", AutoSize = true, Margin = new Padding(10, 7, 2, 0) }, _screenHeight]);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 2, RowCount = 5, AutoScroll = true };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        for (int row = 1; row < layout.RowCount; row++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = "Runtime libraries available for the selected language", AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Top }, 0, 0);
        layout.Controls.Add(_cores, 1, 0);
        layout.Controls.Add(new Label { Text = "Graphics resolution (8-bit indexed color)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        layout.Controls.Add(resolutionControls, 1, 1);
        layout.Controls.Add(new Label { Text = "SQLite amalgamation", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
        layout.Controls.Add(_sqliteAmalgamationPath, 1, 2);
        layout.Controls.Add(new Label
        {
            AutoSize = true,
            MaximumSize = new Size(800, 0),
            Text = "Selected runtime cores are emitted into the generated C program. Graphics requires SDL2 development files; rb_graphics_init() opens the configured resolution and rb_graphics_mode(width, height) selects another. Colors use an 8-bit indexed 256-color palette. SQLite embeds the official sqlite3.c amalgamation; obtain it from sqlite.org and select that file here."
        }, 1, 3);
        layout.Controls.Add(_save, 1, 4);
        Controls.Add(layout);
    }

    public event EventHandler? SaveRequested;

    public void SetLanguage(string sourceExtension)
    {
        ILanguageCore language = CompilerCore.GetLanguage(sourceExtension);
        _languageId = language.Id;
        _supportedRuntimeCoreIds = language.SupportedRuntimeCoreIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (DataGridViewRow row in _cores.Rows)
        {
            if (row.Tag is not RuntimeCoreDefinition core) continue;
            bool hasLanguageBinding = core.LanguageBindings.ContainsKey(language.Id);
            bool supported = _supportedRuntimeCoreIds.Contains(core.Id) && hasLanguageBinding;
            row.Cells[0].ReadOnly = !supported;
            row.Cells[0].Value = supported && row.Cells[0].Value is true;
            row.Cells[2].ToolTipText = supported ? core.Description : $"Not supported by {language.Name}.";
        }
        _cores.Invalidate();
    }

    private void UpdateCustomResolutionState()
    {
        bool custom = string.Equals(_resolution.SelectedItem as string, "Custom", StringComparison.Ordinal);
        _screenWidth.Enabled = custom;
        _screenHeight.Enabled = custom;
        if (custom || _resolution.SelectedItem is not string preset) return;
        string[] dimensions = preset.Split('x', StringSplitOptions.TrimEntries);
        _screenWidth.Value = decimal.Parse(dimensions[0], CultureInfo.InvariantCulture);
        _screenHeight.Value = decimal.Parse(dimensions[1], CultureInfo.InvariantCulture);
    }

    public void Apply(KatjeCompilerProjectConfiguration configuration)
    {
        HashSet<string> enabled = configuration.RuntimeCoreIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (DataGridViewRow row in _cores.Rows)
            if (row.Tag is RuntimeCoreDefinition core)
            {
                bool hasLanguageBinding = _languageId is null || core.LanguageBindings.ContainsKey(_languageId);
                bool supported = (_languageId is null || _supportedRuntimeCoreIds.Contains(core.Id)) && hasLanguageBinding;
                row.Cells[0].Value = supported && enabled.Contains(core.Id);
            }
        _screenWidth.Value = Math.Clamp(configuration.ScreenWidth, 1, 8192);
        _screenHeight.Value = Math.Clamp(configuration.ScreenHeight, 1, 8192);
        string preset = $"{configuration.ScreenWidth} x {configuration.ScreenHeight}";
        _resolution.SelectedItem = Resolutions.Contains(preset, StringComparer.Ordinal) ? preset : "Custom";
        _sqliteAmalgamationPath.Text = configuration.SqliteAmalgamationPath ?? string.Empty;
    }

    public KatjeCompilerProjectConfiguration CreateConfiguration(string targetPlatform)
    {
        _cores.EndEdit();
        return new KatjeCompilerProjectConfiguration(
            targetPlatform,
            _cores.Rows.Cast<DataGridViewRow>().Where(row => row.Tag is RuntimeCoreDefinition && !row.Cells[0].ReadOnly && row.Cells[0].Value is true)
                .Select(row => ((RuntimeCoreDefinition)row.Tag!).Id).Order(StringComparer.OrdinalIgnoreCase).ToArray(),
            decimal.ToInt32(_screenWidth.Value),
            decimal.ToInt32(_screenHeight.Value),
            string.IsNullOrWhiteSpace(_sqliteAmalgamationPath.Text) ? null : _sqliteAmalgamationPath.Text.Trim());
    }
}
