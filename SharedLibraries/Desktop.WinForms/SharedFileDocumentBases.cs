namespace Desktop.WinForms;

public abstract class SharedFileDocumentForm : Form
{
    protected SharedFileDocumentForm(string filePath, Action<Exception, string> exceptionReporter, string documentType)
        : this(Path.GetFullPath(filePath), exceptionReporter, documentType, isSourceName: false)
    {
    }

    protected SharedFileDocumentForm(string displayName, Action<Exception, string> exceptionReporter, string documentType, bool isSourceName)
    {
        FilePath = isSourceName ? string.Empty : displayName;
        ExceptionReporter = exceptionReporter;
        DocumentKind = documentType;
        Text = $"{Path.GetFileName(displayName)} — {documentType}";
        Size = new Size(1000, 720);
        MinimumSize = new Size(600, 420);
        Icon = SystemIcons.Application;
    }

    protected string FilePath { get; }
    protected string DocumentKind { get; }
    protected Action<Exception, string> ExceptionReporter { get; }

    protected void HandleFailure(Exception exception, string action)
    {
        Log.Error(exception, "Action {Action} failed for file {FilePath}", action, FilePath);
        ExceptionReporter(exception, action);
    }

    protected TabControl CreateTabs() => new() { Dock = DockStyle.Fill };

    protected static string FileProperties(string path)
    {
        FileInfo info = new(path);
        return $"File: {info.FullName}{Environment.NewLine}Type: {info.Extension}{Environment.NewLine}Size: {info.Length:N0} bytes{Environment.NewLine}Created: {info.CreationTime}{Environment.NewLine}Modified: {info.LastWriteTime}";
    }

    protected void AddPropertiesTab(TabControl tabs, string title = "File properties")
    {
        var page = new TabPage(title);
        page.Controls.Add(new TextBox { Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, Text = FileProperties(FilePath) });
        tabs.TabPages.Add(page);
        AddAboutTab(tabs);
    }

    protected void AddAboutTab(TabControl tabs)
    {
        var page = new TabPage("About");
        page.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            TextAlign = ContentAlignment.TopLeft,
            Text = $"Purpose: Display the selected {DocumentKind} file in a read-only, type-specific MDI document.\r\n\r\nUse the document tabs, status information, and any viewer controls to inspect the file. The source file remains in its original location and is not changed by this viewer.\r\n\r\nWindow size, selected tab, and resizable pane widths are saved where applicable in the application's existing layout settings. Documents of this type share the remembered default size."
        });
        tabs.TabPages.Add(page);
    }
}

public static class BinaryFilePreview
{
    private const int PreviewLimit = 65_536;

    public static async Task<string> ReadHexAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        byte[] bytes = new byte[PreviewLimit];
        await using var stream = new FileStream(Path.GetFullPath(path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite,
            8192, FileOptions.Asynchronous | FileOptions.SequentialScan);
        int count = 0;
        while (count < bytes.Length)
        {
            int read = await stream.ReadAsync(bytes.AsMemory(count), cancellationToken).ConfigureAwait(false);
            if (read == 0) break;
            count += read;
        }

        var preview = new StringBuilder(count / 16 * 80 + 128);
        for (int offset = 0; offset < count; offset += 16)
        {
            int length = Math.Min(16, count - offset);
            preview.Append(offset.ToString("X8", CultureInfo.InvariantCulture)).Append("  ");
            for (int index = 0; index < 16; index++)
            {
                if (index < length)
                    preview.Append(bytes[offset + index].ToString("X2", CultureInfo.InvariantCulture));
                else
                    preview.Append("  ");
                if (index != 15) preview.Append(' ');
            }
            preview.Append("  ");
            for (int index = 0; index < length; index++)
            {
                byte value = bytes[offset + index];
                preview.Append(value is >= 32 and <= 126 ? (char)value : '.');
            }
            if (offset + length < count) preview.AppendLine();
        }

        if (stream.Length > PreviewLimit)
        {
            if (preview.Length > 0) preview.AppendLine();
            preview.Append("Preview limited to first ").Append(PreviewLimit.ToString("N0", CultureInfo.InvariantCulture))
                .Append(" bytes of ").Append(stream.Length.ToString("N0", CultureInfo.InvariantCulture)).Append(" bytes.");
        }
        return preview.ToString();
    }
}

