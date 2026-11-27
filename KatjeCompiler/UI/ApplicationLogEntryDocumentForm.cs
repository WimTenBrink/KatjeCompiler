namespace KatjeCompiler.UI;

public sealed class ApplicationLogEntryDocumentForm : Form
{
    private readonly ApplicationLogEntry _entry;
    private readonly ToolStripStatusLabel _status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };

    public ApplicationLogEntryDocumentForm(ApplicationLogEntry entry)
    {
        _entry = entry ?? throw new ArgumentNullException(nameof(entry));
        Text = $"Log entry — {entry.Timestamp.ToLocalTime():yyyy-MM-dd HH:mm:ss} — {entry.Level}";
        MinimumSize = new Size(640, 480);
        Size = new Size(980, 720);

        var toolbar = new ToolStrip { Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden };
        toolbar.Items.Add(new ToolStripButton("Copy full entry", null, (_, _) => CopyEntry()));

        var overview = new TabPage("Overview");
        var fields = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            Dock = DockStyle.Top,
            Padding = new Padding(12)
        };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddField(fields, "Date / time", entry.Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.CurrentCulture));
        AddField(fields, "Action", entry.Action ?? string.Empty);
        TextBox level = AddField(fields, "Log level", entry.Level.ToString());
        level.BackColor = GetLevelColor(entry.Level);
        AddField(fields, "Details", entry.Message, multiline: true);
        AddField(fields, "Properties", FormatProperties(entry.Properties), multiline: true);
        AddField(fields, "Exception", entry.Exception ?? string.Empty, multiline: true);
        var scrollableFields = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scrollableFields.Controls.Add(fields);
        overview.Controls.Add(scrollableFields);

        var fullEvent = new TabPage("Full event");
        fullEvent.Controls.Add(new TextBox
        {
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 9F),
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            Text = entry.ToClipboardText(),
            WordWrap = false
        });
        var about = new TabPage("About");
        about.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            Text = "This document is a snapshot of one in-memory Serilog event. The overview presents its timestamp, action, level, rendered details, structured properties, and exception. Copy places the complete formatted event on the clipboard.",
            TextAlign = ContentAlignment.TopLeft
        });
        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.AddRange([overview, fullEvent, about]);
        var status = new StatusStrip();
        status.Items.Add(_status);
        Controls.Add(tabs);
        Controls.Add(status);
        Controls.Add(toolbar);
    }

    private static TextBox AddField(TableLayoutPanel layout, string label, string value, bool multiline = false)
    {
        int row = layout.RowCount++;
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label
        {
            Anchor = AnchorStyles.Left | AnchorStyles.Top,
            AutoSize = true,
            Padding = new Padding(0, 5, 8, 5),
            Text = label
        }, 0, row);
        var field = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = multiline,
            ReadOnly = true,
            ScrollBars = multiline ? ScrollBars.Both : ScrollBars.None,
            Text = value,
            WordWrap = multiline
        };
        if (multiline) field.Height = 90;
        layout.Controls.Add(field, 1, row);
        return field;
    }

    private static string FormatProperties(IReadOnlyDictionary<string, string>? properties) => properties is null
        ? string.Empty
        : string.Join(Environment.NewLine, properties.OrderBy(property => property.Key, StringComparer.OrdinalIgnoreCase)
            .Select(property => $"{property.Key}: {property.Value}"));

    private void CopyEntry()
    {
        try
        {
            Clipboard.SetText(_entry.ToClipboardText());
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
