namespace KatjeCompiler.Forms;

public sealed class GitCommitDocument : Form
{
    private readonly AiTaskQueueService _tasks;
    private readonly Action<Exception, string> _report;
    private readonly CancellationTokenSource _lifetime = new();
    private bool _operationInProgress;
    private readonly TextBox _repository = new() { Dock = DockStyle.Fill, PlaceholderText = "Select a local Git repository" };
    private readonly RichTextBox _message = new() { Dock = DockStyle.Fill, WordWrap = true, Height = 90 };
    private readonly DataGridView _changes = new()
    {
        Dock = DockStyle.Fill,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        MultiSelect = true,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        RowHeadersVisible = false
    };
    private readonly ToolStripStatusLabel _status = new("Select a repository to list changes") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };

    public GitCommitDocument(AiTaskQueueService tasks, Action<Exception, string> report)
    {
        _tasks = tasks;
        _report = report;
        Text = "Git Commit";
        Width = 900;
        Height = 680;
        MinimumSize = new Size(700, 500);
        _changes.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Include", HeaderText = "Commit", FillWeight = 18, SortMode = DataGridViewColumnSortMode.Automatic });
        _changes.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Change", ReadOnly = true, FillWeight = 20, SortMode = DataGridViewColumnSortMode.Automatic });
        _changes.Columns.Add(new DataGridViewTextBoxColumn { Name = "Path", HeaderText = "Repository path", ReadOnly = true, FillWeight = 62, SortMode = DataGridViewColumnSortMode.Automatic });
        _changes.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_changes.IsCurrentCellDirty) _changes.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };

        var pages = new TabControl { Dock = DockStyle.Fill };
        var commitPage = new TabPage("Commit changes");
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 5 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 100));
        var repoRow = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 3, AutoSize = true };
        repoRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        repoRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        repoRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        repoRow.Controls.Add(new Label { Text = "Repository", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 8, 8, 3) }, 0, 0);
        repoRow.Controls.Add(_repository, 1, 0);
        var browse = new Button { Text = "Browse...", AutoSize = true };
        browse.Click += (_, _) => BrowseRepository();
        repoRow.Controls.Add(browse, 2, 0);
        layout.Controls.Add(repoRow, 0, 0);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        var refresh = new Button { Text = "Refresh changes", AutoSize = true };
        refresh.Click += async (_, _) => await RefreshChangesAsync();
        var commit = new Button { Text = "Commit selected", AutoSize = true };
        commit.Click += async (_, _) => await CommitAsync();
        actions.Controls.Add(refresh);
        actions.Controls.Add(commit);
        layout.Controls.Add(actions, 0, 1);
        layout.Controls.Add(_changes, 0, 2);
        layout.Controls.Add(new Label { Text = "Commit message", AutoSize = true, Margin = new Padding(3, 10, 3, 3) }, 0, 3);
        layout.Controls.Add(_message, 0, 4);
        commitPage.Controls.Add(layout);
        var aboutPage = new TabPage("About");
        aboutPage.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20),
            Text = "Select a local repository, refresh its working-tree changes, select the files to include, and enter a commit message. KatjeCompiler stages selected paths and creates a local commit only; it never pushes. The selected files are committed without including other staged paths."
        });
        pages.TabPages.AddRange([commitPage, aboutPage]);
        var status = new StatusStrip();
        status.Items.Add(_status);
        Controls.Add(pages);
        Controls.Add(status);
        FormClosing += (_, _) => _lifetime.Cancel();
        FormClosed += (_, _) => _lifetime.Dispose();
    }

    private void BrowseRepository()
    {
        using var picker = new FolderBrowserDialog { Description = "Select a local Git repository", UseDescriptionForTitle = true };
        if (Directory.Exists(_repository.Text)) picker.SelectedPath = _repository.Text;
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        _repository.Text = picker.SelectedPath;
        _ = RefreshChangesAsync();
    }

    private async Task RefreshChangesAsync()
    {
        string repository = _repository.Text.Trim();
        if (string.IsNullOrWhiteSpace(repository)) { _status.Text = "Select a repository first."; return; }
        if (_operationInProgress) return;
        _operationInProgress = true;
        try
        {
            _status.Text = "Reading repository status...";
            IReadOnlyList<(string State, string Path)> entries = await _tasks.Enqueue("Refresh Git repository changes", async context =>
            {
                context.AddMessage("System", "Running git status for the selected repository.");
                ProcessResult result = await RunGitAsync(repository, ["status", "--porcelain=v1", "-z", "--untracked-files=all", "--no-renames"], context.CancellationToken).ConfigureAwait(false);
                EnsureSuccess(result, "Git status");
                return ParseStatus(result.Output);
            }, _lifetime.Token);
            _changes.Rows.Clear();
            foreach ((string state, string path) in entries) _changes.Rows.Add(true, state, path);
            _status.Text = $"Found {entries.Count} changed path(s).";
        }
        catch (OperationCanceledException) { _status.Text = "Refresh cancelled."; }
        catch (Exception exception)
        {
            _status.Text = "Could not read repository status.";
            _report(exception, "Refresh Git repository changes");
        }
        finally { _operationInProgress = false; }
    }

    private async Task CommitAsync()
    {
        string repository = _repository.Text.Trim();
        string message = _message.Text.Trim();
        string[] selectedPaths = _changes.Rows.Cast<DataGridViewRow>()
            .Where(row => row.Cells["Include"].Value is true)
            .Select(row => row.Cells["Path"].Value as string)
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Cast<string>()
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (string.IsNullOrWhiteSpace(repository)) { _status.Text = "Select a repository first."; return; }
        if (string.IsNullOrWhiteSpace(message)) { _status.Text = "Enter a commit message."; return; }
        if (selectedPaths.Length == 0) { _status.Text = "Select at least one changed path."; return; }
        if (_operationInProgress) return;
        _operationInProgress = true;
        try
        {
            _status.Text = "Creating local commit...";
            string output = await _tasks.Enqueue("Commit selected Git changes", async context =>
            {
                context.AddMessage("System", $"Committing {selectedPaths.Length} selected path(s); no push will be performed.");
                ProcessResult add = await RunGitAsync(repository, ["add", "--", .. selectedPaths], context.CancellationToken).ConfigureAwait(false);
                EnsureSuccess(add, "Stage selected Git paths");
                ProcessResult commit = await RunGitAsync(repository, ["-c", "core.quotepath=false", "commit", "--only", "-m", message, "--", .. selectedPaths], context.CancellationToken).ConfigureAwait(false);
                EnsureSuccess(commit, "Commit selected Git paths");
                return commit.Output;
            }, _lifetime.Token);
            _status.Text = "Local Git commit created.";
            MessageBox.Show(this, output, "Git commit completed", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _operationInProgress = false;
            await RefreshChangesAsync();
        }
        catch (OperationCanceledException) { _status.Text = "Commit cancelled."; }
        catch (Exception exception)
        {
            _status.Text = "Git commit failed.";
            _report(exception, "Commit selected Git changes");
        }
        finally { _operationInProgress = false; }
    }

    private static IReadOnlyList<(string State, string Path)> ParseStatus(string output) => output
        .Split('\0', StringSplitOptions.RemoveEmptyEntries)
        .Where(record => record.Length >= 4)
        .Select(record => (record[..2].Trim(), record[3..]))
        .ToArray();

    private static async Task<ProcessResult> RunGitAsync(string repository, IEnumerable<string> arguments, CancellationToken cancellationToken)
    {
        string fullRepository = Path.GetFullPath(repository);
        if (!Directory.Exists(fullRepository)) throw new DirectoryNotFoundException($"The selected Git repository folder was not found: {fullRepository}");
        var startInfo = new ProcessStartInfo
        {
            FileName = "git",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = fullRepository,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        startInfo.ArgumentList.Add("-C");
        startInfo.ArgumentList.Add(fullRepository);
        foreach (string argument in arguments) startInfo.ArgumentList.Add(argument);
        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start()) throw new InvalidOperationException("Could not start Git. Install Git for Windows and ensure git.exe is on PATH.");
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            throw new InvalidOperationException("Git could not be started. Install Git for Windows and ensure git.exe is on PATH.", exception);
        }
        Task<string> outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        Task<string> errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
        try { await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }
        return new ProcessResult(process.ExitCode, await outputTask.ConfigureAwait(false), await errorTask.ConfigureAwait(false));
    }

    private static void EnsureSuccess(ProcessResult result, string action)
    {
        if (result.ExitCode != 0) throw new InvalidOperationException($"{action} failed (exit code {result.ExitCode}): {result.Error.Trim()}");
    }

    private sealed record ProcessResult(int ExitCode, string Output, string Error);
}
