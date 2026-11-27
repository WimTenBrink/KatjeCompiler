namespace KatjeCompiler.Forms;

public sealed class ProjectSetupPage : TabPage
{
    private readonly ComboBox _resolution = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
    private readonly NumericUpDown _screenWidth = new() { Minimum = 1, Maximum = 8192, Value = 640, Width = 120 };
    private readonly NumericUpDown _screenHeight = new() { Minimum = 1, Maximum = 8192, Value = 480, Width = 120 };
    private readonly TextBox _sqliteAmalgamationPath = new() { Dock = DockStyle.Fill, PlaceholderText = "Path to the official sqlite3.c amalgamation" };
    private readonly Button _save = new() { Text = "Save Setup", AutoSize = true };
    private static readonly string[] Resolutions = ["320 x 200", "640 x 480", "800 x 600", "1024 x 768", "1280 x 720", "1920 x 1080", "Custom"];

    public ProjectSetupPage(bool showSaveButton = true) : base("Build Options")
    {
        _sqliteAmalgamationPath.Text = NativeLibraryDefaults.FindSqliteAmalgamationPath() ?? string.Empty;
        _save.Visible = showSaveButton;
        _save.Click += (_, _) => SaveRequested?.Invoke(this, EventArgs.Empty);
        _resolution.Items.AddRange(Resolutions);
        _resolution.SelectedItem = "640 x 480";
        _resolution.SelectedIndexChanged += (_, _) => UpdateCustomResolutionState();
        UpdateCustomResolutionState();

        var resolutionControls = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
        resolutionControls.Controls.AddRange([_resolution, new Label { Text = "Width", AutoSize = true, Margin = new Padding(10, 7, 2, 0) }, _screenWidth,
            new Label { Text = "Height", AutoSize = true, Margin = new Padding(10, 7, 2, 0) }, _screenHeight]);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 2, RowCount = 4, AutoScroll = true };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int row = 0; row < layout.RowCount; row++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = "Graphics resolution (8-bit indexed color)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        layout.Controls.Add(resolutionControls, 1, 0);
        layout.Controls.Add(new Label { Text = "SQLite amalgamation", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        layout.Controls.Add(_sqliteAmalgamationPath, 1, 1);
        layout.Controls.Add(new Label
        {
            AutoSize = true,
            MaximumSize = new Size(800, 0),
            Text = "Runtime functions supported by the selected language are available automatically; only helpers used by your source are emitted. Graphics requires an SDL2 development SDK for the selected target; Windows SDK files under Libraries are detected automatically. SQLite embeds the official sqlite3.c amalgamation when its APIs are used; a local file under Libraries is selected automatically, or choose one here. The amalgamation directory must also contain sqlite3.h."
        }, 1, 2);
        layout.Controls.Add(_save, 1, 3);
        Controls.Add(layout);
    }

    public event EventHandler? SaveRequested;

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
        _screenWidth.Value = Math.Clamp(configuration.ScreenWidth, 1, 8192);
        _screenHeight.Value = Math.Clamp(configuration.ScreenHeight, 1, 8192);
        string preset = $"{configuration.ScreenWidth} x {configuration.ScreenHeight}";
        _resolution.SelectedItem = Resolutions.Contains(preset, StringComparer.Ordinal) ? preset : "Custom";
        _sqliteAmalgamationPath.Text = configuration.SqliteAmalgamationPath ??
            NativeLibraryDefaults.FindSqliteAmalgamationPath() ?? string.Empty;
    }

    public KatjeCompilerProjectConfiguration CreateConfiguration(string targetPlatform)
    {
        return new KatjeCompilerProjectConfiguration(
            targetPlatform,
            decimal.ToInt32(_screenWidth.Value),
            decimal.ToInt32(_screenHeight.Value),
            string.IsNullOrWhiteSpace(_sqliteAmalgamationPath.Text) ? null : _sqliteAmalgamationPath.Text.Trim());
    }
}
