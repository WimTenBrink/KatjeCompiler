namespace KatjeCompiler.UI;

public sealed class ApplicationLogDocumentForm : Form
{
    private const int DisplayLimit = 200;
    private const string CopyColumnName = "CopyEntry";
    private readonly ApplicationLogBuffer _buffer;
    private readonly DataGridView _grid = new()
    {
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AllowUserToResizeRows = false,
        AutoGenerateColumns = false,
        BackgroundColor = SystemColors.Window,
        BorderStyle = BorderStyle.None,
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
        Dock = DockStyle.Fill,
        MultiSelect = false,
        ReadOnly = true,
        RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect
    };
    private readonly ComboBox _levelFilter = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    private readonly ToolStripStatusLabel _status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };

    public ApplicationLogDocumentForm(ApplicationLogBuffer buffer)
    {
        _buffer = buffer ?? throw new ArgumentNullException(nameof(buffer));
        Text = "Application Log (latest 200 entries)";
        MinimumSize = new Size(800, 500);
        Size = new Size(1180, 720);

        _levelFilter.Items.Add("All levels");
        _levelFilter.Items.AddRange(Enum.GetNames<LogEventLevel>().Cast<object>().ToArray());
        _levelFilter.SelectedIndex = 0;
        var toolbar = new ToolStrip { Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden };
        toolbar.Items.Add(new ToolStripLabel("Log level:"));
        toolbar.Items.Add(new ToolStripControlHost(_levelFilter));
        toolbar.Items.Add(new ToolStripButton("Refresh", null, (_, _) => RefreshRows()));

        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Timestamp",
            HeaderText = "Date / time",
            Width = 190,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Action",
            HeaderText = "Action",
            Width = 180,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Level",
            HeaderText = "Level",
            Width = 90,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Details",
            HeaderText = "Details",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _grid.Columns.Add(new DataGridViewButtonColumn
        {
            Name = CopyColumnName,
            HeaderText = "",
            Text = "Copy",
            UseColumnTextForButtonValue = true,
            Width = 72,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _grid.CellContentClick += OnCellContentClick;
        _grid.CellDoubleClick += (_, args) =>
        {
            if (args.RowIndex >= 0 && _grid.Columns[args.ColumnIndex].Name != CopyColumnName)
                OpenEntry(_grid.Rows[args.RowIndex]);
        };
        _grid.KeyDown += OnGridKeyDown;
        _grid.CellToolTipTextNeeded += (_, args) =>
        {
            if (args.RowIndex >= 0 && _grid.Rows[args.RowIndex].Tag is ApplicationLogEntry entry)
                args.ToolTipText = entry.Message;
        };
        _levelFilter.SelectedIndexChanged += (_, _) => RefreshRows();

        var entriesPage = new TabPage("Entries");
        entriesPage.Controls.Add(_grid);
        entriesPage.Controls.Add(toolbar);
        var aboutPage = new TabPage("About");
        aboutPage.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            Text = "This document shows the latest 200 in-memory Serilog events, newest first. Choose a log level to filter the list. Each row can be copied, and double-clicking or pressing Enter opens the complete entry and its structured properties in a separate MDI document.",
            TextAlign = ContentAlignment.TopLeft
        });
        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.AddRange([entriesPage, aboutPage]);
        var status = new StatusStrip();
        status.Items.Add(_status);
        Controls.Add(tabs);
        Controls.Add(status);

        _buffer.Updated += OnBufferUpdated;
        FormClosed += (_, _) => _buffer.Updated -= OnBufferUpdated;
        Shown += (_, _) => RefreshRows();
    }

    public void RefreshRows()
    {
        if (IsDisposed || Disposing) return;

        ApplicationLogEntry? selected = _grid.CurrentRow?.Tag as ApplicationLogEntry;
        string? level = _levelFilter.SelectedIndex <= 0 ? null : _levelFilter.SelectedItem?.ToString();
        ApplicationLogEntry[] entries = _buffer.GetNewestFirst()
            .Take(DisplayLimit)
            .Where(entry => level is null || entry.Level.ToString().Equals(level, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        _grid.SuspendLayout();
        _grid.Rows.Clear();
        int selectedRowIndex = -1;
        foreach (ApplicationLogEntry entry in entries)
        {
            int rowIndex = _grid.Rows.Add(
                entry.Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.CurrentCulture),
                entry.Action ?? string.Empty,
                entry.Level,
                entry.Message,
                "Copy");
            DataGridViewRow row = _grid.Rows[rowIndex];
            row.Tag = entry;
            row.DefaultCellStyle.BackColor = GetLevelColor(entry.Level);
            row.Cells["Details"].ToolTipText = entry.Message;
            if (ReferenceEquals(entry, selected)) selectedRowIndex = rowIndex;
        }
        _grid.ResumeLayout();

        if (selectedRowIndex < 0 && _grid.Rows.Count > 0) selectedRowIndex = 0;
        if (selectedRowIndex >= 0)
        {
            _grid.Rows[selectedRowIndex].Selected = true;
            _grid.CurrentCell = _grid.Rows[selectedRowIndex].Cells[0];
        }
        _status.Text = $"Showing {_grid.Rows.Count} of the latest {DisplayLimit} entries.";
    }

    private void OnBufferUpdated(object? sender, EventArgs e)
    {
        if (IsDisposed || Disposing || !IsHandleCreated) return;
        if (InvokeRequired) BeginInvoke((Action)RefreshRows);
        else RefreshRows();
    }

    private void OnCellContentClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || _grid.Columns[e.ColumnIndex].Name != CopyColumnName) return;
        CopyEntry(_grid.Rows[e.RowIndex]);
    }

    private void OnGridKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter && _grid.CurrentRow is { } row)
        {
            e.SuppressKeyPress = true;
            OpenEntry(row);
        }
        else if (e.Control && e.KeyCode == Keys.C && _grid.CurrentRow is { } selected)
        {
            e.SuppressKeyPress = true;
            CopyEntry(selected);
        }
        else if (e.KeyCode == Keys.F5)
        {
            e.SuppressKeyPress = true;
            RefreshRows();
        }
    }

    private void OpenEntry(DataGridViewRow row)
    {
        if (row.Tag is not ApplicationLogEntry entry) return;
        var document = new ApplicationLogEntryDocumentForm(entry) { MdiParent = MdiParent };
        document.Show();
        document.Activate();
    }

    private void CopyEntry(DataGridViewRow row)
    {
        if (row.Tag is not ApplicationLogEntry entry) return;
        try
        {
            Clipboard.SetText(entry.ToClipboardText());
            _status.Text = "Log entry copied to the clipboard.";
        }
        catch (Exception exception) when (exception is ExternalException or InvalidOperationException)
        {
            Log.Error(exception, "Unable to copy an application log entry to the clipboard");
            _status.Text = $"Unable to copy the log entry: {exception.Message}";
        }
    }

    private static Color GetLevelColor(LogEventLevel level) => level switch
    {
        LogEventLevel.Fatal => Color.LightCoral,
        LogEventLevel.Error => Color.MistyRose,
        LogEventLevel.Warning => Color.LemonChiffon,
        LogEventLevel.Information => Color.Honeydew,
        LogEventLevel.Debug => Color.AliceBlue,
        LogEventLevel.Verbose => Color.Lavender,
        _ => Color.Gainsboro
    };
}
