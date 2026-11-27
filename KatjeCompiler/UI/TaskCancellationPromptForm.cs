namespace KatjeCompiler.UI;

internal sealed class TaskCancellationPromptForm : Form
{
    private readonly Action<bool> _respond;
    private bool _answered;

    public TaskCancellationPromptForm(string taskName, TimeSpan elapsed, Action<bool> respond)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(taskName);
        _respond = respond ?? throw new ArgumentNullException(nameof(respond));
        Text = "AI task is still running";
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ClientSize = new Size(440, 150);

        var layout = new TableLayoutPanel
        {
            ColumnCount = 1,
            Dock = DockStyle.Fill,
            Padding = new Padding(12),
            RowCount = 2
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Text = $"'{taskName}' has been running for {elapsed:g}. The provider may still be working. Would you like to request cancellation?",
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 0);

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false
        };
        var keepRunning = new Button { AutoSize = true, Text = "Keep running" };
        var cancel = new Button { AutoSize = true, Text = "Cancel AI task" };
        keepRunning.Click += (_, _) => Respond(cancelTask: false);
        cancel.Click += (_, _) => Respond(cancelTask: true);
        buttons.Controls.AddRange([keepRunning, cancel]);
        layout.Controls.Add(buttons, 0, 1);
        Controls.Add(layout);
        AcceptButton = keepRunning;
        CancelButton = keepRunning;
        FormClosed += (_, _) =>
        {
            if (!_answered) Respond(cancelTask: false);
        };
    }

    private void Respond(bool cancelTask)
    {
        if (_answered) return;
        _answered = true;
        _respond(cancelTask);
        Close();
    }
}
