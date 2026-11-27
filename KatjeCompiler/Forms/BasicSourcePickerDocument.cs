namespace KatjeCompiler.Forms;

public sealed class BasicSourcePickerDocument : Form
{
    private readonly Action<string> _selectPath;
    private readonly bool _saveMode;
    private readonly string _preferredExtension;
    private readonly TextBox _path = new() { Dock = DockStyle.Top, PlaceholderText = "Path to any registered language source file" };
    private readonly Label _message = new() { AutoSize = true, ForeColor = Color.Firebrick };

    public BasicSourcePickerDocument(Action<string> selectPath, bool saveMode = false, string preferredExtension = ".bas")
    {
        _selectPath = selectPath;
        _saveMode = saveMode;
        _preferredExtension = BasicProjectWorkspaceService.NormalizeSourceExtension(preferredExtension);
        Text = saveMode ? "Save Source File" : "Open Source File";
        Width = 620;
        Height = 290;
        MinimumSize = new Size(480, 240);
        var tabs = new TabControl { Dock = DockStyle.Fill };
        var pathPage = new TabPage("Source Path");
        var aboutPage = new TabPage("About");
        var layout = new TableLayoutPanel { Dock = DockStyle.Top, Padding = new Padding(12), ColumnCount = 1, RowCount = 4, Height = 130 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = saveMode ? "Enter the destination path for a registered language source file:" : "Enter the full path of a registered language source file:", AutoSize = true });
        layout.Controls.Add(_path);
        layout.Controls.Add(_message);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.RightToLeft, AutoSize = true };
        var selectButton = new Button { Text = saveMode ? "Save" : "Open", AutoSize = true };
        var cancelButton = new Button { Text = "Close", AutoSize = true };
        selectButton.Click += (_, _) => SelectPath();
        cancelButton.Click += (_, _) => Close();
        buttons.Controls.Add(selectButton);
        buttons.Controls.Add(cancelButton);
        layout.Controls.Add(buttons);
        pathPage.Controls.Add(layout);
        aboutPage.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20),
            Text = "This non-modal MDI document selects a local source path. Open imports source files supported by a registered language core into the named workspace; Save appends the active language extension when no supported extension is supplied."
        });
        tabs.TabPages.AddRange([pathPage, aboutPage]);
        Controls.Add(tabs);
        AcceptButton = selectButton;
        CancelButton = cancelButton;
    }

    private void SelectPath()
    {
        string entered = _path.Text.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(entered))
        {
            _message.Text = "Enter a source path.";
            return;
        }
        try
        {
            string fullPath = Path.GetFullPath(entered);
            string extension = Path.GetExtension(fullPath);
            if (!CompilerCore.IsSupportedExtension(extension))
            {
                if (!_saveMode) { _message.Text = $"No language core supports the '{extension}' extension."; return; }
                fullPath += _preferredExtension;
            }
            _selectPath(fullPath);
            Close();
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            _message.Text = exception.Message;
        }
    }
}
