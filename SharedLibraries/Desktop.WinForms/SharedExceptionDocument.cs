namespace Desktop.WinForms;

public static class SharedExceptionDocuments
{
    public static Form Show(Form owner, string action, Exception exception, WindowLayoutService? layout = null,
        Func<Task>? retry = null)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentNullException.ThrowIfNull(exception);
        Form mdiOwner = owner.IsMdiContainer ? owner : owner.MdiParent ??
            throw new InvalidOperationException("Exception documents must be opened from an MDI workspace.");
        var document = new SharedExceptionDocumentForm(mdiOwner, action, exception, retry)
        {
            MdiParent = mdiOwner
        };
        layout?.RestoreAndTrack(document, $"{nameof(SharedExceptionDocumentForm)}:{Guid.NewGuid():N}",
            sharedSizeKey: nameof(SharedExceptionDocumentForm));
        document.Show();
        document.Activate();
        return document;
    }
}

public sealed class SharedExceptionDocumentForm : Form
{
    private readonly Form _mdiOwner;
    private readonly Exception _exception;
    private readonly string _action;
    private readonly Func<Task>? _retry;
    private readonly string _report;
    private readonly Label _status = new() { AutoSize = true, Text = "Exception details are available for review." };

    public SharedExceptionDocumentForm(Form mdiOwner, string action, Exception exception, Func<Task>? retry = null)
    {
        _mdiOwner = mdiOwner ?? throw new ArgumentNullException(nameof(mdiOwner));
        _action = action ?? throw new ArgumentNullException(nameof(action));
        _exception = exception ?? throw new ArgumentNullException(nameof(exception));
        _retry = retry;
        _report = $"Timestamp: {DateTimeOffset.Now:O}{Environment.NewLine}Action: {action}{Environment.NewLine}" +
            $"Project: {System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name ?? Application.ProductName}{Environment.NewLine}" +
            $"Application: {Application.ProductName} {Application.ProductVersion}{Environment.NewLine}" +
            $"Runtime: {RuntimeInformation.FrameworkDescription}{Environment.NewLine}Operating system: {RuntimeInformation.OSDescription}{Environment.NewLine}" +
            $"Process ID: {Environment.ProcessId}{Environment.NewLine}{Environment.NewLine}{exception}";
        Text = $"{action} — Exception";
        Size = new Size(900, 650);
        MinimumSize = new Size(620, 420);
        BuildDocument();
    }

    private void BuildDocument()
    {
        var header = new Label
        {
            Dock = DockStyle.Top,
            Height = 62,
            Padding = new Padding(12),
            Text = $"Action: {_action}{Environment.NewLine}{_exception.Message}",
            AutoEllipsis = true
        };
        var tabs = new TabControl { Dock = DockStyle.Fill };
        var details = new TabPage("Exception details");
        details.Controls.Add(new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            WordWrap = false,
            Font = new Font("Consolas", 9),
            Text = _report
        });
        var about = new TabPage("About recovery");
        about.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            Text = "Review or copy the complete report. Retry repeats the failed action when a retry operation is available. Continue closes this report and returns to the workspace. Quit closes the application.",
            AutoSize = false
        });
        tabs.TabPages.AddRange([details, about]);

        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, Padding = new Padding(8, 6, 8, 4), WrapContents = false };
        var copy = new Button { Text = "Copy", AutoSize = true };
        copy.Click += (_, _) => CopyReport();
        var retry = new Button { Text = "Retry", AutoSize = true, Enabled = _retry is not null };
        retry.Click += async (_, _) => await RetryAsync();
        var continueButton = new Button { Text = "Continue", AutoSize = true };
        continueButton.Click += (_, _) => Close();
        var quit = new Button { Text = "Quit", AutoSize = true };
        quit.Click += (_, _) => { Close(); _mdiOwner.Close(); };
        footer.Controls.AddRange([copy, _status, retry, continueButton, quit]);
        Controls.Add(tabs);
        Controls.Add(footer);
        Controls.Add(header);
    }

    private void CopyReport()
    {
        try
        {
            Clipboard.SetText(_report);
            _status.Text = "Exception details copied to clipboard.";
        }
        catch (Exception exception) when (exception is ExternalException or InvalidOperationException)
        {
            Log.Warning(exception, "Unable to copy exception report to clipboard");
            _status.Text = $"Could not copy the report: {exception.Message}";
        }
    }

    private async Task RetryAsync()
    {
        if (_retry is null) return;
        try
        {
            await _retry();
            Close();
        }
        catch (Exception exception)
        {
            Log.Error(exception, "Retry failed for action {Action}", _action);
            SharedExceptionDocuments.Show(_mdiOwner, $"Retry: {_action}", exception);
        }
    }
}
