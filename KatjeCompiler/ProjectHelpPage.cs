namespace KatjeCompiler;

public sealed class ProjectHelpPage : TabPage
{
    private sealed record ManualChoice(string Name, Func<string> Load)
    {
        public override string ToString() => Name;
    }

    private readonly AiTaskQueueService _tasks;
    private readonly CancellationToken _lifetimeToken;
    private readonly ComboBox _manuals = new() { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly RichTextBox _content = new() { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = true, DetectUrls = true, BackColor = Color.White, BorderStyle = BorderStyle.None, Font = new Font("Segoe UI", 10F), ScrollBars = RichTextBoxScrollBars.Vertical };
    private readonly Label _error = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Visible = false };
    private int _manualSelectionVersion;

    public ProjectHelpPage(ILanguageCore language, AiTaskQueueService tasks, CancellationToken lifetimeToken) : base("Help")
    {
        ArgumentNullException.ThrowIfNull(language);
        _tasks = tasks ?? throw new ArgumentNullException(nameof(tasks));
        _lifetimeToken = lifetimeToken;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(8) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(_manuals, 0, 0);
        var contentPanel = new Panel { Dock = DockStyle.Fill };
        contentPanel.Controls.Add(_content);
        contentPanel.Controls.Add(_error);
        layout.Controls.Add(contentPanel, 0, 1);
        Controls.Add(layout);

        _manuals.Items.Add(new ManualChoice($"{language.Name} language reference", language.GetManualMarkdown));
        foreach (IRuntimeCore runtime in ProjectRuntimeCoreCatalog.CreateCores()
            .Where(core => core.LanguageBindings.ContainsKey(language.Id))
            .OrderBy(core => core.Definition.Name, StringComparer.OrdinalIgnoreCase))
            _manuals.Items.Add(new ManualChoice($"{runtime.Definition.Name} runtime", () => runtime.GetManual(language.Id)));
        _manuals.SelectedIndexChanged += async (_, _) => await ShowSelectedManualAsync();
        _manuals.SelectedIndex = 0;
    }

    private async Task ShowSelectedManualAsync()
    {
        if (_manuals.SelectedItem is not ManualChoice choice) return;
        int selectionVersion = ++_manualSelectionVersion;
        _error.Visible = false;
        try
        {
            IReadOnlyList<ProjectHelpMarkdownRenderer.Run> runs = await _tasks.Enqueue($"Render {choice.Name}", context =>
            {
                context.AddMessage("System", $"Loading and rendering the {choice.Name} Markdown reference.");
                return Task.FromResult(ProjectHelpMarkdownRenderer.Parse(choice.Load()));
            }, _lifetimeToken);
            if (IsDisposed || selectionVersion != _manualSelectionVersion) return;
            ProjectHelpMarkdownRenderer.Display(_content, runs);
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed && selectionVersion == _manualSelectionVersion) ShowError("Manual loading cancelled.");
        }
        catch (Exception exception)
        {
            if (!IsDisposed && selectionVersion == _manualSelectionVersion) ShowError($"Could not load {choice.Name}: {exception.Message}");
        }
    }

    private void ShowError(string message)
    {
        _error.Text = message;
        _error.Visible = true;
        _error.BringToFront();
    }
}
