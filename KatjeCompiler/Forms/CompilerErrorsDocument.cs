namespace KatjeCompiler.Forms;

public sealed record CompilerDiagnostic(string Severity, string FilePath, int Line, int Column, string Message);

public sealed class CompilerErrorsDocument : Form
{
    private static readonly Regex ClangDiagnostic = new(
        @"^(?<file>.+?):(?<line>\d+):(?<column>\d+):\s*(?<severity>fatal error|error|warning|note):\s*(?<message>.*)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex MsvcDiagnostic = new(
        @"^(?<file>.+?)\((?<line>\d+)(?:,(?<column>\d+))?\)\s*:\s*(?<severity>fatal error|error|warning|note)(?:\s+[^:]+)?\s*:\s*(?<message>.*)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private readonly DataGridView _diagnostics = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        MultiSelect = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        RowHeadersVisible = false
    };
    private readonly Action<CompilerDiagnostic> _navigate;

    public CompilerErrorsDocument(string title, string standardOutput, string standardError, Action<CompilerDiagnostic> navigate,
        IEnumerable<CompilerDiagnostic>? suppliedDiagnostics = null)
    {
        _navigate = navigate;
        Text = title;
        Width = 900;
        Height = 560;
        MinimumSize = new Size(640, 380);

        _diagnostics.Columns.Add(new DataGridViewTextBoxColumn { Name = "Severity", HeaderText = "Type", FillWeight = 12 });
        _diagnostics.Columns.Add(new DataGridViewTextBoxColumn { Name = "Location", HeaderText = "File", FillWeight = 32 });
        _diagnostics.Columns.Add(new DataGridViewTextBoxColumn { Name = "Line", HeaderText = "Line", FillWeight = 8 });
        _diagnostics.Columns.Add(new DataGridViewTextBoxColumn { Name = "Column", HeaderText = "Column", FillWeight = 8 });
        _diagnostics.Columns.Add(new DataGridViewTextBoxColumn { Name = "Message", HeaderText = "Compiler message", FillWeight = 40 });
        _diagnostics.CellDoubleClick += (_, args) => NavigateSelected(args.RowIndex);

        List<CompilerDiagnostic> entries = suppliedDiagnostics?.ToList() ?? [];
        entries.AddRange(ParseDiagnostics(standardOutput, standardError));
        if (entries.Count == 0)
            entries.Add(new CompilerDiagnostic("Build", string.Empty, 0, 0,
                string.IsNullOrWhiteSpace(standardError) ? "The compiler failed without reporting a diagnostic." : standardError.Trim()));
        foreach (CompilerDiagnostic item in entries)
            _diagnostics.Rows.Add(item.Severity, item.FilePath, item.Line > 0 ? item.Line : string.Empty,
                item.Column > 0 ? item.Column : string.Empty, item.Message);
        var instruction = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(8),
            Text = "Compiler diagnostics. Select a row and choose Go to line, or double-click it, to highlight the reported location."
        };
        var output = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            WordWrap = true,
            Font = new Font("Consolas", 9F),
            Text = string.Join(Environment.NewLine, new[] { standardOutput, standardError }.Where(text => !string.IsNullOrWhiteSpace(text)))
        };
        var tabs = new TabControl { Dock = DockStyle.Fill };
        var errorPage = new TabPage("Diagnostics");
        errorPage.Controls.Add(_diagnostics);
        var outputPage = new TabPage("Full compiler output");
        outputPage.Controls.Add(output);
        tabs.TabPages.AddRange([errorPage, outputPage]);
        var goTo = new Button { Text = "Go to line", AutoSize = true, Enabled = entries.Any(item => item.Line > 0) };
        goTo.Click += (_, _) => NavigateSelected(_diagnostics.CurrentRow?.Index ?? -1);
        _diagnostics.SelectionChanged += (_, _) => goTo.Enabled = HasNavigableSelection();
        var close = new Button { Text = "Close", AutoSize = true };
        close.Click += (_, _) => Close();
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
        buttons.Controls.AddRange([close, goTo]);
        Controls.Add(tabs);
        Controls.Add(buttons);
        Controls.Add(instruction);
    }

    private static List<CompilerDiagnostic> ParseDiagnostics(string standardOutput, string standardError)
    {
        var entries = new List<CompilerDiagnostic>();
        foreach (string line in new[] { standardOutput, standardError }.SelectMany(text => text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)))
        {
            Match match = ClangDiagnostic.Match(line.Trim());
            if (!match.Success) match = MsvcDiagnostic.Match(line.Trim());
            if (!match.Success || !int.TryParse(match.Groups["line"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int lineNumber)) continue;
            entries.Add(new CompilerDiagnostic(
                match.Groups["severity"].Value,
                match.Groups["file"].Value,
                lineNumber,
                int.TryParse(match.Groups["column"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int column) ? column : 0,
                match.Groups["message"].Value));
        }
        return entries;
    }

    private bool HasNavigableSelection() => _diagnostics.CurrentRow?.Cells["Line"].Value is int line && line > 0;

    private void NavigateSelected(int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= _diagnostics.Rows.Count) return;
        DataGridViewRow row = _diagnostics.Rows[rowIndex];
        if (row.Cells["Line"].Value is not int line || line <= 0) return;
        int column = row.Cells["Column"].Value is int value ? value : 0;
        _navigate(new CompilerDiagnostic(
            row.Cells["Severity"].Value?.ToString() ?? "Error",
            row.Cells["Location"].Value?.ToString() ?? string.Empty,
            line,
            column,
            row.Cells["Message"].Value?.ToString() ?? string.Empty));
    }
}
