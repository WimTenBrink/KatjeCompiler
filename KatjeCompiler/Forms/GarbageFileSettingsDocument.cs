namespace KatjeCompiler.Forms;

using KatjeCompiler.Documents;

public sealed class GarbageFileSettingsDocument : Form
{
    private readonly BrowserGarbageFileSettingsService _settings;
    private readonly Action<Exception, string> _report;
    private readonly ListView _rulesView = new() { Dock = DockStyle.Fill, CheckBoxes = true, FullRowSelect = true, HideSelection = false, View = View.Details };
    private readonly TextBox _name = new() { Width = 260, PlaceholderText = "Rule name" };
    private readonly TextBox _pattern = new() { Width = 220, PlaceholderText = "Filename pattern, e.g. *.tmp" };
    private readonly ToolStripStatusLabel _status = new("Loading rules…") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly CancellationTokenSource _lifetime = new();
    private readonly List<KatjeCompilerFileCleanupRule> _rules = [];
    private bool _updatingList;

    public GarbageFileSettingsDocument(BrowserGarbageFileSettingsService settings, Action<Exception, string> exceptionReporter)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _report = exceptionReporter ?? throw new ArgumentNullException(nameof(exceptionReporter));
        Text = "Garbage File Cleanup Settings";
        Size = new Size(900, 600);
        MinimumSize = new Size(680, 440);
        _rulesView.Columns.Add("Rule", 230);
        _rulesView.Columns.Add("Filename pattern", 240);
        _rulesView.Columns.Add("Enabled", 90);
        _rulesView.ItemCheck += OnRuleItemCheck;
        _rulesView.SelectedIndexChanged += (_, _) => LoadSelectedRule();

        var fields = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(6) };
        fields.Controls.AddRange([
            new Label { Text = "Name:", AutoSize = true, Margin = new Padding(3, 7, 2, 0) }, _name,
            new Label { Text = "Filename pattern:", AutoSize = true, Margin = new Padding(10, 7, 2, 0) }, _pattern,
            CreateButton("Add", async (_, _) => await AddRuleAsync()),
            CreateButton("Update selected", async (_, _) => await UpdateRuleAsync()),
            CreateButton("Delete selected", async (_, _) => await DeleteRuleAsync())
        ]);
        var status = new StatusStrip();
        status.Items.Add(_status);
        status.Items.Add(new ToolStripStatusLabel { Text = "Patterns use * and ? wildcards and match file names only. Disabled rules are preserved but not deleted." });
        var rulesPage = new TabPage("Cleanup rules");
        rulesPage.Controls.Add(_rulesView);
        rulesPage.Controls.Add(fields);
        rulesPage.Controls.Add(status);
        var aboutPage = new TabPage("About");
        aboutPage.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(18),
            Text = "The Remove garbage files action in either file browser deletes matching files in the currently browsed folder only. It never deletes subfolders. Each checked rule is matched against the complete file name using * and ? wildcards. The default rules cover Windows thumbnail databases, macOS Finder metadata, Windows download-zone sidecars sometimes exposed on Linux/Samba shares, Paint Shop Pro browse cache files, and Office lock files. desktop.ini is disabled by default because it can contain intentional folder customization. Windows NTFS normally stores Zone.Identifier as a hidden alternate data stream attached to a file, not as a separate directory entry; Windows Explorer does not list that stream as a separate file. Linux filesystems and some SMB configurations expose it as a colon-suffixed sidecar file instead."
        });
        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.AddRange([rulesPage, aboutPage]);
        Controls.Add(tabs);
        Shown += async (_, _) => await LoadRulesAsync();
        FormClosed += (_, _) => { _lifetime.Cancel(); _lifetime.Dispose(); };
    }

    private static Button CreateButton(string label, EventHandler handler)
    {
        var button = new Button { Text = label, AutoSize = true };
        button.Click += handler;
        return button;
    }

    private void OnRuleItemCheck(object? sender, ItemCheckEventArgs e)
    {
        if (_updatingList || e.Index < 0 || e.Index >= _rules.Count)
            return;
        int index = e.Index;
        KatjeCompilerFileCleanupRule oldRule = _rules[index];
        KatjeCompilerFileCleanupRule updated = oldRule with { Enabled = e.NewValue == CheckState.Checked };
        _rules[index] = updated;
        BeginInvoke(async () =>
        {
            try
            {
                await SaveRulesAsync();
                if (index < _rulesView.Items.Count)
                    _rulesView.Items[index].SubItems[2].Text = updated.Enabled ? "Yes" : "No";
                _status.Text = $"Saved cleanup rule '{updated.Name}'.";
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or JsonException)
            {
                _rules[index] = oldRule;
                RefreshRuleList(index);
                Report(exception, "Save garbage-file cleanup setting");
            }
        });
    }

    private async Task LoadRulesAsync()
    {
        try
        {
            IReadOnlyList<KatjeCompilerFileCleanupRule> rules = await _settings.LoadRulesAsync(_lifetime.Token);
            _rules.Clear();
            _rules.AddRange(rules);
            RefreshRuleList();
            _status.Text = $"{_rules.Count:N0} cleanup rules loaded.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or JsonException)
        {
            _status.Text = $"Could not load cleanup rules: {exception.Message}";
            Report(exception, "Load garbage-file cleanup settings");
        }
    }

    private async Task AddRuleAsync()
    {
        try
        {
            var rule = new KatjeCompilerFileCleanupRule(_name.Text.Trim(), _pattern.Text.Trim());
            KatjeCompilerFileCleanupRule[] candidate = [.. _rules, rule];
            await _settings.SaveRulesAsync(candidate, _lifetime.Token);
            _rules.Add(rule);
            RefreshRuleList(_rules.Count - 1);
            _status.Text = $"Added cleanup rule '{rule.Name}'.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or JsonException)
        {
            _status.Text = exception.Message;
            Report(exception, "Add garbage-file cleanup rule");
        }
    }

    private async Task UpdateRuleAsync()
    {
        if (_rulesView.SelectedIndices.Count == 0)
        {
            _status.Text = "Select a cleanup rule to update.";
            return;
        }
        int index = _rulesView.SelectedIndices[0];
        KatjeCompilerFileCleanupRule oldRule = _rules[index];
        try
        {
            var updated = new KatjeCompilerFileCleanupRule(_name.Text.Trim(), _pattern.Text.Trim(), oldRule.Enabled);
            KatjeCompilerFileCleanupRule[] candidate = [.. _rules];
            candidate[index] = updated;
            await _settings.SaveRulesAsync(candidate, _lifetime.Token);
            _rules[index] = updated;
            RefreshRuleList(index);
            _status.Text = $"Updated cleanup rule '{updated.Name}'.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or JsonException)
        {
            _status.Text = exception.Message;
            Report(exception, "Update garbage-file cleanup rule");
        }
    }

    private async Task DeleteRuleAsync()
    {
        if (_rulesView.SelectedIndices.Count == 0)
        {
            _status.Text = "Select a cleanup rule to delete.";
            return;
        }
        int index = _rulesView.SelectedIndices[0];
        List<KatjeCompilerFileCleanupRule> candidate = [.. _rules];
        candidate.RemoveAt(index);
        try
        {
            await _settings.SaveRulesAsync(candidate, _lifetime.Token);
            _rules.RemoveAt(index);
            RefreshRuleList(Math.Min(index, _rules.Count - 1));
            _status.Text = "Cleanup rule deleted.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or JsonException)
        {
            _status.Text = $"Could not delete cleanup rule: {exception.Message}";
            Report(exception, "Delete garbage-file cleanup rule");
        }
    }

    private async Task SaveRulesAsync() => await _settings.SaveRulesAsync(_rules, _lifetime.Token);

    private void RefreshRuleList(int selectedIndex = -1)
    {
        _updatingList = true;
        try
        {
            _rulesView.BeginUpdate();
            _rulesView.Items.Clear();
            foreach (KatjeCompilerFileCleanupRule rule in _rules)
            {
                var item = new ListViewItem(rule.Name) { Checked = rule.Enabled, Tag = rule };
                item.SubItems.Add(rule.Pattern);
                item.SubItems.Add(rule.Enabled ? "Yes" : "No");
                _rulesView.Items.Add(item);
            }
            if (selectedIndex >= 0 && selectedIndex < _rulesView.Items.Count)
            {
                _rulesView.Items[selectedIndex].Selected = true;
                _rulesView.Items[selectedIndex].Focused = true;
            }
            _rulesView.EndUpdate();
        }
        finally { _updatingList = false; }
    }

    private void LoadSelectedRule()
    {
        if (_rulesView.SelectedIndices.Count == 0)
            return;
        KatjeCompilerFileCleanupRule rule = _rules[_rulesView.SelectedIndices[0]];
        _name.Text = rule.Name;
        _pattern.Text = rule.Pattern;
    }

    private void Report(Exception exception, string action)
    {
        Log.Error(exception, "{Action} failed", action);
        _report(exception, action);
    }
}
