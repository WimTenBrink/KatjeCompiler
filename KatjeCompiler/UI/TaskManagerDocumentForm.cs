namespace KatjeCompiler.UI;

public sealed class TaskManagerDocumentForm : Form
{
    private readonly IBackgroundTaskSource[] _sources;
    private readonly WindowLayoutService? _windowLayout;
    private readonly System.Windows.Forms.Timer _refreshTimer = new() { Interval = 1000 };
    private readonly Dictionary<Guid, DateTimeOffset> _nextLongRunningPrompt = [];
    private readonly Dictionary<Guid, TaskCancellationPromptForm> _openCancellationPrompts = [];
    private readonly HashSet<Guid> _knownTaskIds = [];
    private bool _initialRowsLoaded;
    private readonly DataGridView _tasks = new()
    {
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AutoGenerateColumns = false,
        BackgroundColor = SystemColors.Window,
        Dock = DockStyle.Fill,
        MultiSelect = false,
        ReadOnly = true,
        RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect
    };
    private readonly DataGridView _activity = new()
    {
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AutoGenerateColumns = false,
        BackgroundColor = SystemColors.Window,
        Dock = DockStyle.Fill,
        MultiSelect = false,
        ReadOnly = true,
        RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect
    };
    private readonly Label _summary = new() { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8) };
    private readonly ToolStripStatusLabel _status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private bool _refreshPending;

    public TaskManagerDocumentForm(IEnumerable<IBackgroundTaskSource> sources, WindowLayoutService? windowLayout = null)
    {
        ArgumentNullException.ThrowIfNull(sources);
        _sources = sources.Distinct().ToArray();
        if (_sources.Length == 0) throw new ArgumentException("At least one task source is required.", nameof(sources));
        _windowLayout = windowLayout;
        Text = "Background Tasks";
        MinimumSize = new Size(850, 560);
        Size = new Size(1200, 780);

        AddTaskColumn("Name", "Task", 240);
        AddTaskColumn("Category", "Type", 90);
        AddTaskColumn("Status", "Status", 95);
        AddTaskColumn("Created", "Created", 145);
        AddTaskColumn("Elapsed", "Elapsed", 100);
        AddTaskColumn("CurrentAction", "Current action", 210);
        AddTaskColumn("ParentTaskName", "Parent", 140);
        AddTaskColumn("Error", "Error", 220);
        AddActivityColumn("Timestamp", "Time", 170);
        AddActivityColumn("Action", "Update type", 140);
        AddActivityColumn("Details", "Plan, progress, and results", 680);

        var tasksPage = new TabPage("Tasks");
        var tasksLayout = new TableLayoutPanel { ColumnCount = 1, Dock = DockStyle.Fill, RowCount = 2 };
        tasksLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
        tasksLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
        var detailPanel = new Panel { Dock = DockStyle.Fill };
        detailPanel.Controls.Add(_activity);
        detailPanel.Controls.Add(_summary);
        tasksLayout.Controls.Add(_tasks, 0, 0);
        tasksLayout.Controls.Add(detailPanel, 0, 1);
        tasksPage.Controls.Add(tasksLayout);

        var aboutPage = new TabPage("About");
        aboutPage.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            Text = "Background work is queued and processed by cancellable worker services. This grid shows queued/waiting, running, completed, failed, and cancelled tasks. Elapsed time updates every second. AI tasks running longer than 30 seconds prompt whether to cancel, then ask again every 30 seconds while still running. Use Clear finished to remove completed/cancelled tasks or Clear failed to remove failed tasks. Select or open a task to review its purpose, plan, progress, decisions, and results. Feedback contains concise plans and decision summaries, not private chain-of-thought.",
            TextAlign = ContentAlignment.TopLeft
        });
        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.AddRange([tasksPage, aboutPage]);

        var toolbar = new ToolStrip { Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden };
        toolbar.Items.Add(new ToolStripButton("Open task", null, (_, _) => OpenSelectedTask()));
        toolbar.Items.Add(new ToolStripButton("Cancel selected", null, (_, _) => CancelSelectedTask()));
        toolbar.Items.Add(new ToolStripButton("Retry selected", null, (_, _) => RetrySelectedTask()));
        toolbar.Items.Add(new ToolStripSeparator());
        toolbar.Items.Add(new ToolStripButton("Clear finished", null, (_, _) => ClearFinishedTasks()));
        toolbar.Items.Add(new ToolStripButton("Clear failed", null, (_, _) => ClearFailedTasks()));
        toolbar.Items.Add(new ToolStripButton("Refresh", null, (_, _) => RefreshRows()));
        var status = new StatusStrip();
        status.Items.Add(_status);
        Controls.Add(tabs);
        Controls.Add(toolbar);
        Controls.Add(status);

        _tasks.SelectionChanged += (_, _) => RefreshSelectedActivity();
        _tasks.CellDoubleClick += (_, args) => { if (args.RowIndex >= 0) OpenSelectedTask(); };
        _tasks.KeyDown += OnTaskGridKeyDown;
        foreach (IBackgroundTaskSource source in _sources) source.Updated += OnSourceUpdated;
        _refreshTimer.Tick += (_, _) => RefreshElapsedTimes();
        FormClosed += (_, _) =>
        {
            _refreshTimer.Stop();
            _refreshTimer.Dispose();
            foreach (IBackgroundTaskSource source in _sources) source.Updated -= OnSourceUpdated;
            foreach (TaskCancellationPromptForm prompt in _openCancellationPrompts.Values.ToArray()) prompt.Close();
            _openCancellationPrompts.Clear();
        };
        Shown += (_, _) =>
        {
            RefreshRows();
            _refreshTimer.Start();
        };
    }

    public void RefreshRows()
    {
        if (IsDisposed || Disposing) return;
        Guid? selectedId = GetSelectedTask()?.Id;
        BackgroundTaskSnapshot[] all = _sources.SelectMany(source => source.GetTasks())
            .OrderByDescending(task => task.CreatedUtc)
            .ToArray();
        BackgroundTaskSnapshot? addedTask = _initialRowsLoaded
            ? all.FirstOrDefault(task => !_knownTaskIds.Contains(task.Id))
            : null;
        _knownTaskIds.Clear();
        _knownTaskIds.UnionWith(all.Select(task => task.Id));
        _initialRowsLoaded = true;
        _tasks.SuspendLayout();
        _tasks.Rows.Clear();
        int selectedIndex = -1;
        for (int index = 0; index < all.Length; index++)
        {
            BackgroundTaskSnapshot task = all[index];
            int rowIndex = _tasks.Rows.Add(task.Name, task.Category, task.Status, task.CreatedUtc.ToLocalTime().ToString("g"),
                FormatElapsed(task), task.CurrentAction ?? string.Empty, task.ParentTaskName ?? string.Empty, task.Error ?? string.Empty);
            DataGridViewRow row = _tasks.Rows[rowIndex];
            row.Tag = task.Id;
            row.DefaultCellStyle.BackColor = GetStatusColor(task.Status);
            if (task.Id == selectedId) selectedIndex = rowIndex;
        }
        _tasks.ResumeLayout();
        if (addedTask is not null)
        {
            selectedIndex = Array.FindIndex(all, task => task.Id == addedTask.Id);
            if (selectedIndex >= 0) _tasks.FirstDisplayedScrollingRowIndex = selectedIndex;
        }
        if (selectedIndex < 0 && _tasks.Rows.Count > 0) selectedIndex = 0;
        if (selectedIndex >= 0)
        {
            _tasks.Rows[selectedIndex].Selected = true;
            _tasks.CurrentCell = _tasks.Rows[selectedIndex].Cells[0];
        }
        _status.Text = $"{all.Length} task(s): {all.Count(task => task.Status == BackgroundTaskStatus.Running)} running, " +
            $"{all.Count(task => task.Status == BackgroundTaskStatus.Waiting)} waiting.";
        RefreshSelectedActivity();
        UpdateLongRunningPrompts(all);
    }

    private static string FormatElapsed(BackgroundTaskSnapshot task)
    {
        DateTimeOffset start = task.StartedUtc ?? task.CreatedUtc;
        TimeSpan elapsed = (task.CompletedUtc ?? DateTimeOffset.UtcNow) - start;
        return elapsed < TimeSpan.Zero ? TimeSpan.Zero.ToString("g") : elapsed.ToString("g");
    }

    private void RefreshElapsedTimes()
    {
        if (IsDisposed || Disposing) return;
        BackgroundTaskSnapshot[] tasks = _sources.SelectMany(source => source.GetTasks()).ToArray();
        var tasksById = tasks.ToDictionary(task => task.Id);
        foreach (DataGridViewRow row in _tasks.Rows)
            if (row.Tag is Guid id && tasksById.TryGetValue(id, out BackgroundTaskSnapshot? task))
                row.Cells["Elapsed"].Value = FormatElapsed(task);
        if (GetSelectedTask() is { } selectedTask)
            _summary.Text = BuildTaskSummary(selectedTask);
        UpdateLongRunningPrompts(tasks);
    }

    private static string BuildTaskSummary(BackgroundTaskSnapshot task) =>
        $"{task.Name} | {task.Status} | {task.Category} | Purpose: {task.Purpose} | Current: {task.CurrentAction ?? "Idle"} | Elapsed: {FormatElapsed(task)}" +
        (task.ParentTaskName is null ? string.Empty : $" | Parent: {task.ParentTaskName}") +
        (task.Error is null ? string.Empty : $" | Error: {task.Error}");

    private void UpdateLongRunningPrompts(IReadOnlyList<BackgroundTaskSnapshot> tasks)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        var runningAi = tasks.Where(task => task.Category.Equals("AI", StringComparison.OrdinalIgnoreCase) &&
            task.Status == BackgroundTaskStatus.Running).ToDictionary(task => task.Id);
        foreach (Guid taskId in _nextLongRunningPrompt.Keys.Where(id => !runningAi.ContainsKey(id)).ToArray())
        {
            _nextLongRunningPrompt.Remove(taskId);
            if (_openCancellationPrompts.Remove(taskId, out TaskCancellationPromptForm? prompt)) prompt.Close();
        }

        foreach (BackgroundTaskSnapshot task in runningAi.Values)
        {
            DateTimeOffset started = task.StartedUtc ?? task.CreatedUtc;
            if (!_nextLongRunningPrompt.TryGetValue(task.Id, out DateTimeOffset nextPrompt))
                nextPrompt = started.AddSeconds(30);
            if (now < nextPrompt || _openCancellationPrompts.ContainsKey(task.Id))
            {
                _nextLongRunningPrompt[task.Id] = nextPrompt;
                continue;
            }

            TimeSpan elapsed = now - started;
            var prompt = new TaskCancellationPromptForm(task.Name, elapsed, cancel => OnLongRunningPromptResponse(task.Id, cancel));
            _nextLongRunningPrompt[task.Id] = now.AddSeconds(30);
            _openCancellationPrompts[task.Id] = prompt;
            prompt.FormClosed += (_, _) => _openCancellationPrompts.Remove(task.Id);
            prompt.Show(this);
        }
    }

    private void OnLongRunningPromptResponse(Guid taskId, bool cancelTask)
    {
        _openCancellationPrompts.Remove(taskId);
        if (cancelTask)
        {
            foreach (IBackgroundTaskSource source in _sources)
                if (source.Cancel(taskId))
                {
                    _nextLongRunningPrompt.Remove(taskId);
                    return;
                }
            _nextLongRunningPrompt.Remove(taskId);
            return;
        }

        bool stillRunning = _sources.SelectMany(source => source.GetTasks()).Any(task => task.Id == taskId &&
            task.Category.Equals("AI", StringComparison.OrdinalIgnoreCase) && task.Status == BackgroundTaskStatus.Running);
        if (stillRunning) _nextLongRunningPrompt[taskId] = DateTimeOffset.UtcNow.AddSeconds(30);
    }

    private void AddTaskColumn(string name, string header, int width) => _tasks.Columns.Add(new DataGridViewTextBoxColumn
    {
        Name = name,
        HeaderText = header,
        Width = width,
        SortMode = DataGridViewColumnSortMode.Automatic
    });

    private void AddActivityColumn(string name, string header, int width) => _activity.Columns.Add(new DataGridViewTextBoxColumn
    {
        Name = name,
        HeaderText = header,
        Width = width,
        SortMode = DataGridViewColumnSortMode.Automatic
    });

    private void OnSourceUpdated(object? sender, EventArgs e)
    {
        if (IsDisposed || Disposing || !IsHandleCreated || _refreshPending) return;
        _refreshPending = true;
        BeginInvoke(() =>
        {
            _refreshPending = false;
            RefreshRows();
        });
    }

    private void OnTaskGridKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            e.SuppressKeyPress = true;
            OpenSelectedTask();
        }
        else if (e.KeyCode == Keys.Delete)
        {
            e.SuppressKeyPress = true;
            CancelSelectedTask();
        }
        else if (e.KeyCode == Keys.F5)
        {
            e.SuppressKeyPress = true;
            RefreshRows();
        }
    }

    private BackgroundTaskSnapshot? GetSelectedTask()
    {
        if (_tasks.CurrentRow?.Tag is not Guid id) return null;
        return _sources.SelectMany(source => source.GetTasks()).FirstOrDefault(task => task.Id == id);
    }

    private void RefreshSelectedActivity()
    {
        BackgroundTaskSnapshot? task = GetSelectedTask();
        _activity.Rows.Clear();
        if (task is null)
        {
            _summary.Text = "Select a task to view its purpose and processed items.";
            return;
        }
        _summary.Text = BuildTaskSummary(task);
        foreach (BackgroundTaskActivity activity in task.Activity.OrderByDescending(item => item.Timestamp))
            _activity.Rows.Add(activity.Timestamp.ToLocalTime().ToString("g"), activity.Action, activity.Details);
    }

    private void OpenSelectedTask()
    {
        if (GetSelectedTask() is not { } task) return;
        BackgroundTaskDetailsDocumentForm? existing = MdiParent?.MdiChildren
            .OfType<BackgroundTaskDetailsDocumentForm>().FirstOrDefault(form => form.TaskId == task.Id);
        if (existing is not null) { existing.Activate(); return; }
        var document = new BackgroundTaskDetailsDocumentForm(_sources, task.Id) { MdiParent = MdiParent };
        _windowLayout?.RestoreAndTrack(document, nameof(BackgroundTaskDetailsDocumentForm),
            sharedSizeKey: nameof(BackgroundTaskDetailsDocumentForm));
        document.Show();
        document.Activate();
    }

    private void CancelSelectedTask()
    {
        if (_tasks.CurrentRow?.Tag is not Guid id) return;
        foreach (IBackgroundTaskSource source in _sources)
            if (source.Cancel(id)) return;
        _status.Text = "The selected task has finished or cannot be cancelled.";
    }

    private void RetrySelectedTask()
    {
        if (_tasks.CurrentRow?.Tag is not Guid id) return;
        foreach (IBackgroundTaskSource source in _sources)
            if (source.Retry(id)) return;
        _status.Text = "The selected task is not a retryable failure.";
    }

    private void ClearFinishedTasks() => ClearTasks(AiTaskCleanupKind.Finished);

    private void ClearFailedTasks() => ClearTasks(AiTaskCleanupKind.Failed);

    private void ClearTasks(AiTaskCleanupKind kind)
    {
        BackgroundTaskStatus[] statuses = kind == AiTaskCleanupKind.Finished
            ? [BackgroundTaskStatus.Completed, BackgroundTaskStatus.Cancelled]
            : [BackgroundTaskStatus.Failed];
        int count = _sources.SelectMany(source => source.GetTasks()).Count(task => statuses.Contains(task.Status));
        if (count == 0)
        {
            _status.Text = kind == AiTaskCleanupKind.Finished ? "There are no finished tasks to clear." : "There are no failed tasks to clear.";
            return;
        }
        string label = kind == AiTaskCleanupKind.Finished ? "finished (completed or cancelled)" : "failed";
        if (MessageBox.Show(this, $"Remove all {count} {label} task(s) from the task history?", "Clear task history",
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

        int removed = 0;
        foreach (IBackgroundTaskSource source in _sources)
            removed += kind == AiTaskCleanupKind.Finished ? source.RemoveFinished() : source.RemoveFailed();
        _status.Text = $"Cleared {removed} {label} task(s).";
        RefreshRows();
    }

    private enum AiTaskCleanupKind { Finished, Failed }

    private static Color GetStatusColor(BackgroundTaskStatus status) => status switch
    {
        BackgroundTaskStatus.Running => Color.LightCyan,
        BackgroundTaskStatus.Completed => Color.Honeydew,
        BackgroundTaskStatus.Failed => Color.MistyRose,
        BackgroundTaskStatus.Cancelled => Color.Gainsboro,
        _ => Color.LemonChiffon
    };
}

public sealed class BackgroundTaskDetailsDocumentForm : Form
{
    private readonly IBackgroundTaskSource[] _sources;
    private readonly Guid _taskId;
    private readonly System.Windows.Forms.Timer _elapsedTimer = new() { Interval = 1000 };
    private readonly Label _summary = new() { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8) };
    private readonly DataGridView _activity = new()
    {
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AutoGenerateColumns = false,
        BackgroundColor = SystemColors.Window,
        Dock = DockStyle.Fill,
        ReadOnly = true,
        RowHeadersVisible = false
    };

    public Guid TaskId => _taskId;

    public BackgroundTaskDetailsDocumentForm(IEnumerable<IBackgroundTaskSource> sources, Guid taskId)
    {
        _sources = sources.ToArray();
        _taskId = taskId;
        Text = "Background Task Details";
        MinimumSize = new Size(680, 460);
        Size = new Size(960, 660);
        _activity.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Time", Width = 180, SortMode = DataGridViewColumnSortMode.Automatic });
        _activity.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Update type", Width = 160, SortMode = DataGridViewColumnSortMode.Automatic });
        _activity.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Plan, progress, and results", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, SortMode = DataGridViewColumnSortMode.Automatic });
        var about = new TabPage("About");
        about.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            Text = "A task records its purpose, plan, progress, result, current operation, final status, and any exception. Elapsed time updates every second. Running AI tasks prompt every 30 seconds to continue or request cancellation; providers may still need several minutes for image or video work. Child and follow-up tasks refer to their parent when available.",
            TextAlign = ContentAlignment.TopLeft
        });
        var activity = new TabPage("Processed items");
        activity.Controls.Add(_activity);
        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.AddRange([activity, about]);
        Controls.Add(tabs);
        foreach (IBackgroundTaskSource source in _sources) source.Updated += OnSourceUpdated;
        _elapsedTimer.Tick += (_, _) => RefreshTask(refreshActivity: false);
        FormClosed += (_, _) =>
        {
            _elapsedTimer.Stop();
            _elapsedTimer.Dispose();
            foreach (IBackgroundTaskSource source in _sources) source.Updated -= OnSourceUpdated;
        };
        Shown += (_, _) =>
        {
            RefreshTask();
            _elapsedTimer.Start();
        };
    }

    private void OnSourceUpdated(object? sender, EventArgs e)
    {
        if (IsDisposed || Disposing || !IsHandleCreated) return;
        if (InvokeRequired) BeginInvoke((Action)(() => RefreshTask()));
        else RefreshTask();
    }

    private void RefreshTask(bool refreshActivity = true)
    {
        if (IsDisposed || Disposing) return;
        BackgroundTaskSnapshot? task = _sources.SelectMany(source => source.GetTasks()).FirstOrDefault(item => item.Id == _taskId);
        if (task is null)
        {
            _summary.Text = "This task is no longer available.";
            return;
        }
        Text = task.Name;
        DateTimeOffset started = task.StartedUtc ?? task.CreatedUtc;
        TimeSpan elapsed = (task.CompletedUtc ?? DateTimeOffset.UtcNow) - started;
        _summary.Text = $"{task.Name} | {task.Status} | {task.Category} | Purpose: {task.Purpose} | Current: {task.CurrentAction ?? "Idle"} | Elapsed: {elapsed:g}" +
            (task.ParentTaskName is null ? string.Empty : $" | Parent: {task.ParentTaskName}") +
            (task.Error is null ? string.Empty : $" | Error: {task.Error}");
        if (!refreshActivity) return;
        _activity.Rows.Clear();
        foreach (BackgroundTaskActivity item in task.Activity.OrderByDescending(item => item.Timestamp))
            _activity.Rows.Add(item.Timestamp.ToLocalTime().ToString("g"), item.Action, item.Details);
    }
}
