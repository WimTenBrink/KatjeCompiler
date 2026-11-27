// Copyright © 2026 Knowledge And Technology Joyfully Engaged (Katje).
namespace KatjeCompiler.Browser;

internal static class BrowserFormHelpers
{
    private sealed class GridSortState
    {
        public string? PropertyName { get; set; }
        public bool Descending { get; set; }
        public bool ApplyingSort { get; set; }
    }

    private sealed class GridValueComparer : IComparer<object?>
    {
        public static GridValueComparer Instance { get; } = new();

        public int Compare(object? left, object? right)
        {
            if (ReferenceEquals(left, right)) return 0;
            if (left is null) return -1;
            if (right is null) return 1;
            if (left is string leftText && right is string rightText)
                return StringComparer.CurrentCultureIgnoreCase.Compare(leftText, rightText);
            if (left.GetType() == right.GetType() && left is IComparable comparable)
                return comparable.CompareTo(right);
            return StringComparer.CurrentCultureIgnoreCase.Compare(Convert.ToString(left), Convert.ToString(right));
        }
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DataGridView, GridSortState> SortStates = new();

    public static DataGridView CreateGrid()
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AutoGenerateColumns = true,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            RowHeadersVisible = false,
            BackgroundColor = SystemColors.Window
        };
        grid.DataBindingComplete += (_, _) =>
        {
            foreach (DataGridViewColumn column in grid.Columns)
                if (column.SortMode != DataGridViewColumnSortMode.NotSortable)
                    column.SortMode = DataGridViewColumnSortMode.Programmatic;
            GridSortState state = SortStates.GetValue(grid, static _ => new GridSortState());
            if (!state.ApplyingSort && state.PropertyName is not null)
                ApplySort(grid, state, preserveSelection: false);
        };
        grid.ColumnHeaderMouseClick += (_, args) =>
        {
            DataGridViewColumn column = grid.Columns[args.ColumnIndex];
            if (column.SortMode == DataGridViewColumnSortMode.NotSortable || string.IsNullOrWhiteSpace(column.DataPropertyName))
                return;
            GridSortState state = SortStates.GetValue(grid, static _ => new GridSortState());
            state.Descending = state.PropertyName == column.DataPropertyName && !state.Descending;
            state.PropertyName = column.DataPropertyName;
            ApplySort(grid, state, preserveSelection: true);
        };
        return grid;
    }

    private static void ApplySort(DataGridView grid, GridSortState state, bool preserveSelection)
    {
        DataGridViewColumn? column = grid.Columns.Cast<DataGridViewColumn>()
            .FirstOrDefault(candidate => candidate.DataPropertyName == state.PropertyName);
        if (column is null || grid.Rows.Count == 0)
            return;
        string sortColumnName = column.Name;
        object? selectedItem = preserveSelection ? grid.CurrentRow?.DataBoundItem : null;
        string? selectedColumnName = preserveSelection ? grid.CurrentCell?.OwningColumn?.Name : null;
        object[] items = grid.Rows.Cast<DataGridViewRow>()
            .Select(row => row.DataBoundItem)
            .Where(item => item is not null)
            .Cast<object>()
            .ToArray();
        if (items.Length == 0)
            return;
        System.ComponentModel.PropertyDescriptor? property = System.ComponentModel.TypeDescriptor.GetProperties(items[0])
            .Find(state.PropertyName!, ignoreCase: true);
        if (property is null)
            return;
        object[] sorted = (state.Descending
            ? items.OrderByDescending(item => property.GetValue(item), GridValueComparer.Instance)
            : items.OrderBy(item => property.GetValue(item), GridValueComparer.Instance)).ToArray();
        Array typedSorted = Array.CreateInstance(items[0].GetType(), sorted.Length);
        Array.Copy(sorted, typedSorted, sorted.Length);
        state.ApplyingSort = true;
        try
        {
            grid.DataSource = typedSorted;
        }
        finally
        {
            state.ApplyingSort = false;
        }
        DataGridViewColumn? sortedColumn = grid.Columns.Cast<DataGridViewColumn>()
            .FirstOrDefault(candidate => candidate.Name == sortColumnName);
        if (sortedColumn is null)
            return;
        foreach (DataGridViewColumn gridColumn in grid.Columns)
            gridColumn.HeaderCell.SortGlyphDirection = SortOrder.None;
        sortedColumn.HeaderCell.SortGlyphDirection = state.Descending ? SortOrder.Descending : SortOrder.Ascending;
        if (selectedItem is null)
            return;
        DataGridViewRow? selectedRow = grid.Rows.Cast<DataGridViewRow>()
            .FirstOrDefault(row => ReferenceEquals(row.DataBoundItem, selectedItem))
            ?? grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(row => Equals(row.DataBoundItem, selectedItem));
        if (selectedRow is null)
            return;
        DataGridViewColumn? selectedColumn = selectedColumnName is null ? null : grid.Columns.Cast<DataGridViewColumn>()
            .FirstOrDefault(candidate => candidate.Name == selectedColumnName);
        grid.CurrentCell = selectedRow.Cells[selectedColumn is { Visible: true } ? selectedColumn.Index : sortedColumn.Index];
    }

    public static Button CreateButton(string label, EventHandler handler)
    {
        var button = new Button { Text = label, AutoSize = true, Margin = new Padding(3), UseVisualStyleBackColor = true };
        button.Click += handler;
        return button;
    }

    public static void ShowChild(Form parent, Form child)
    {
        var mdiParent = parent.IsMdiContainer ? parent : parent.MdiParent;
        if (mdiParent is not null)
            child.MdiParent = mdiParent;
        child.Show();
        child.Activate();
    }
}

public sealed class BrowserSessionsDocumentForm : Form
{
    private readonly BrowserSessionService _service;
    private readonly Action<Exception, string>? _exceptionReporter;
    private readonly Func<BrowserPrivacyReportInput, CancellationToken, Task<string>>? _analysisCallback;
    private readonly DataGridView _grid = BrowserFormHelpers.CreateGrid();
    private readonly TextBox _name = new() { Width = 180, PlaceholderText = "Session name" };
    private readonly TextBox _home = new() { Width = 340, PlaceholderText = "https://example.com/" };
    private readonly CheckBox _confirmDelete = new() { Text = "Confirm delete", AutoSize = true };
    private readonly Label _status = new() { AutoSize = true, Text = "Ready" };
    private string? _selectedId;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly CancellationToken _cancellationToken;

    public BrowserSessionsDocumentForm(BrowserSessionService service, Action<Exception, string>? exceptionReporter = null,
        Func<BrowserPrivacyReportInput, CancellationToken, Task<string>>? analysisCallback = null)
    {
        _service = service;
        _exceptionReporter = exceptionReporter;
        _analysisCallback = analysisCallback;
        _cancellationToken = _lifetime.Token;
        Text = "Browser Sessions";
        Width = 1000;
        Height = 680;
        MinimizeBox = true;
        var tabs = new TabControl { Dock = DockStyle.Fill };
        var sessionsTab = new TabPage("Sessions");
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(8) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var commands = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        commands.Controls.AddRange([_name, _home, _confirmDelete,
            BrowserFormHelpers.CreateButton("New", async (_, _) => await CreateAsync()),
            BrowserFormHelpers.CreateButton("Save selected", async (_, _) => await SaveAsync()),
            BrowserFormHelpers.CreateButton("Delete selected", async (_, _) => await DeleteAsync()),
            BrowserFormHelpers.CreateButton("Open browser", (_, _) => OpenBrowser()),
            BrowserFormHelpers.CreateButton("Session details", (_, _) => OpenDetails())]);
        layout.Controls.Add(commands, 0, 0);
        layout.Controls.Add(_grid, 0, 1);
        layout.Controls.Add(_status, 0, 2);
        sessionsTab.Controls.Add(layout);
        var about = new TabPage("About");
        about.Controls.Add(new Label { Dock = DockStyle.Fill, Padding = new Padding(16), Text = "Manage independent browser sessions. Each session has a stable, private WebView2 profile directory. Session and preference records are stored in the shared SQLite database under LocalAppData\\Katje\\Browser. Deleting a session removes its metadata but retains the profile directory so active WebView2 processes are not disrupted." });
        tabs.TabPages.Add(sessionsTab);
        tabs.TabPages.Add(about);
        Controls.Add(tabs);
        _grid.SelectionChanged += (_, _) => SelectCurrentRow();
        Load += async (_, _) => await RefreshAsync();
        FormClosed += (_, _) => _lifetime.Cancel();
        FormClosed += (_, _) => _lifetime.Dispose();
    }

    private async Task RefreshAsync()
    {
        try
        {
            _grid.DataSource = await _service.GetSessionsAsync(_cancellationToken);
            _status.Text = $"{_grid.Rows.Count} sessions";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Report(ex, "Loading browser sessions");
        }
    }

    private void SelectCurrentRow()
    {
        if (_grid.CurrentRow?.DataBoundItem is not BrowserSessionSummary session)
            return;
        _selectedId = session.Id;
        _name.Text = session.Name;
        _home.Text = session.HomeUrl;
    }

    private async Task CreateAsync()
    {
        try
        {
            var session = await _service.CreateSessionAsync(_name.Text, _home.Text, _cancellationToken);
            _selectedId = session.Id;
            await RefreshAsync();
            _status.Text = "Session created.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Report(ex, "Creating browser session");
        }
    }

    private async Task SaveAsync()
    {
        if (_selectedId is null)
        {
            _status.Text = "Select a session first.";
            return;
        }
        try
        {
            await _service.UpdateSessionAsync(_selectedId, _name.Text, _home.Text, _cancellationToken);
            await RefreshAsync();
            _status.Text = "Session saved.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Report(ex, "Saving browser session");
        }
    }

    private async Task DeleteAsync()
    {
        if (_selectedId is null)
        {
            _status.Text = "Select a session first.";
            return;
        }
        if (!_confirmDelete.Checked)
        {
            _status.Text = "Check Confirm delete before removing a session.";
            return;
        }
        try
        {
            await _service.DeleteSessionAsync(_selectedId, _cancellationToken);
            _selectedId = null;
            _confirmDelete.Checked = false;
            await RefreshAsync();
            _status.Text = "Session metadata deleted. Its profile directory is retained.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Report(ex, "Deleting browser session");
        }
    }

    private void OpenBrowser()
    {
        if (_selectedId is null)
        {
            _status.Text = "Select a session first.";
            return;
        }
        BrowserWorkspace.OpenBrowser(this, _service, _selectedId, exceptionReporter: _exceptionReporter, analysisCallback: _analysisCallback);
    }

    private void OpenDetails()
    {
        if (_selectedId is null)
        {
            _status.Text = "Select a session first.";
            return;
        }
        BrowserFormHelpers.ShowChild(this, new BrowserSessionDocumentForm(_service, _selectedId, _analysisCallback, _exceptionReporter));
    }

    private void Report(Exception exception, string action)
    {
        Log.Error(exception, "{Action} failed", action);
        if (IsDisposed || Disposing || !IsHandleCreated)
            return;
        if (InvokeRequired)
        {
            BeginInvoke(() => Report(exception, action));
            return;
        }
        _status.Text = $"{action} failed: {exception.Message}";
        _exceptionReporter?.Invoke(exception, action);
    }
}

public sealed class BrowserFavoritesDocumentForm : Form
{
    private readonly BrowserSessionService _service;
    private readonly Action<Exception, string>? _exceptionReporter;
    private readonly Func<BrowserPrivacyReportInput, CancellationToken, Task<string>>? _analysisCallback;
    private readonly DataGridView _grid = BrowserFormHelpers.CreateGrid();
    private readonly TextBox _name = new() { Width = 180, PlaceholderText = "Favorite name" };
    private readonly TextBox _url = new() { Width = 320, PlaceholderText = "https://example.com/" };
    private readonly ComboBox _session = new() { Width = 180, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _openTarget = new() { Width = 180, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckBox _confirmDelete = new() { Text = "Confirm delete", AutoSize = true };
    private readonly Label _status = new() { AutoSize = true, Text = "Ready" };
    private readonly CancellationTokenSource _lifetime = new();
    private readonly CancellationToken _cancellationToken;
    private BrowserFavoriteSummary? _selected;

    public BrowserFavoritesDocumentForm(BrowserSessionService service, Action<Exception, string>? exceptionReporter = null,
        Func<BrowserPrivacyReportInput, CancellationToken, Task<string>>? analysisCallback = null)
    {
        _service = service;
        _exceptionReporter = exceptionReporter;
        _analysisCallback = analysisCallback;
        _cancellationToken = _lifetime.Token;
        Text = "Browser Favorites";
        Width = 1000;
        Height = 680;
        var tabs = new TabControl { Dock = DockStyle.Fill };
        var favoritesTab = new TabPage("Favorites");
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(8) };
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        bar.Controls.AddRange([_name, _url, _session, _openTarget, _confirmDelete,
            BrowserFormHelpers.CreateButton("Add", async (_, _) => await AddAsync()),
            BrowserFormHelpers.CreateButton("Save selected", async (_, _) => await SaveAsync()),
            BrowserFormHelpers.CreateButton("Delete selected", async (_, _) => await DeleteAsync()),
            BrowserFormHelpers.CreateButton("Open in originating session", (_, _) => OpenFavorite(false)),
            BrowserFormHelpers.CreateButton("Open in selected session", (_, _) => OpenFavorite(true))]);
        panel.Controls.Add(bar, 0, 0);
        panel.Controls.Add(_grid, 0, 1);
        panel.Controls.Add(_status, 0, 2);
        favoritesTab.Controls.Add(panel);
        var about = new TabPage("About");
        about.Controls.Add(new Label { Dock = DockStyle.Fill, Padding = new Padding(16), Text = "Favorites are associated with their originating session. Opening a favorite uses that session by default; choose another session in the session selector to open it elsewhere. Favorite URLs are validated as HTTP or HTTPS." });
        tabs.TabPages.Add(favoritesTab);
        tabs.TabPages.Add(about);
        Controls.Add(tabs);
        _grid.SelectionChanged += (_, _) => SelectCurrentRow();
        Load += async (_, _) => await RefreshAsync();
        FormClosed += (_, _) => _lifetime.Cancel();
        FormClosed += (_, _) => _lifetime.Dispose();
    }

    private async Task RefreshAsync()
    {
        try
        {
            var sessions = await _service.GetSessionsAsync(_cancellationToken);
            _session.DataSource = sessions.ToList();
            _session.DisplayMember = nameof(BrowserSessionSummary.Name);
            _session.ValueMember = nameof(BrowserSessionSummary.Id);
            _openTarget.DataSource = sessions.ToList();
            _openTarget.DisplayMember = nameof(BrowserSessionSummary.Name);
            _openTarget.ValueMember = nameof(BrowserSessionSummary.Id);
            _grid.DataSource = await _service.GetFavoritesAsync(cancellationToken: _cancellationToken);
            _status.Text = $"{_grid.Rows.Count} favorites";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Report(ex, "Loading browser favorites");
        }
    }

    private void SelectCurrentRow()
    {
        if (_grid.CurrentRow?.DataBoundItem is not BrowserFavoriteSummary item)
            return;
        _selected = item;
        _name.Text = item.Name;
        _url.Text = item.Url;
    }

    private async Task AddAsync()
    {
        if (_session.SelectedValue is not string sessionId)
        {
            _status.Text = "Create or select a session first.";
            return;
        }
        try
        {
            await _service.AddFavoriteAsync(sessionId, _name.Text, _url.Text, _cancellationToken);
            await RefreshAsync();
            _status.Text = "Favorite added.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Report(ex, "Adding browser favorite");
        }
    }

    private async Task SaveAsync()
    {
        if (_selected is null)
        {
            _status.Text = "Select a favorite first.";
            return;
        }
        try
        {
            await _service.UpdateFavoriteAsync(_selected.Id, _name.Text, _url.Text, _cancellationToken);
            await RefreshAsync();
            _status.Text = "Favorite saved.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Report(ex, "Saving browser favorite");
        }
    }

    private async Task DeleteAsync()
    {
        if (_selected is null)
        {
            _status.Text = "Select a favorite first.";
            return;
        }
        if (!_confirmDelete.Checked)
        {
            _status.Text = "Check Confirm delete before removing a favorite.";
            return;
        }
        try
        {
            await _service.DeleteFavoriteAsync(_selected.Id, _cancellationToken);
            _selected = null;
            _confirmDelete.Checked = false;
            await RefreshAsync();
            _status.Text = "Favorite deleted.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Report(ex, "Deleting browser favorite");
        }
    }

    private void OpenFavorite(bool useSelectedSession)
    {
        if (_selected is null)
        {
            _status.Text = "Select a favorite first.";
            return;
        }
        var sessionId = useSelectedSession ? _openTarget.SelectedValue as string : _selected.SessionId;
        if (sessionId is null)
        {
            _status.Text = "Select a session to open this favorite.";
            return;
        }
        BrowserWorkspace.OpenBrowser(this, _service, sessionId, _selected.Url, _exceptionReporter, _analysisCallback);
    }

    private void Report(Exception exception, string action)
    {
        Log.Error(exception, "{Action} failed", action);
        if (IsDisposed || Disposing || !IsHandleCreated)
            return;
        if (InvokeRequired)
        {
            BeginInvoke(() => Report(exception, action));
            return;
        }
        _status.Text = $"{action} failed: {exception.Message}";
        _exceptionReporter?.Invoke(exception, action);
    }
}
