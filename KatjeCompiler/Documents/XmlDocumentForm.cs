using KatjeCompiler.UI;

namespace KatjeCompiler.Documents;

public sealed class XmlDocumentForm : SharedFileDocumentForm
{
    private readonly FlowLayoutPanel _nestedGrids = new() { Dock = DockStyle.Fill, AutoScroll = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight };

    public XmlDocumentForm(string path, Action<Exception, string> exceptionReporter) : base(path, exceptionReporter, "XML")
    {
        var tabs = CreateTabs();
        var page = new TabPage("XML structure");
        page.Controls.Add(_nestedGrids);
        tabs.TabPages.Add(page);
        AddPropertiesTab(tabs);
        Controls.Add(tabs);
        Shown += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            await using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            XDocument document = await XDocument.LoadAsync(stream, LoadOptions.None, CancellationToken.None);
            if (document.Root is null) throw new InvalidDataException("The XML document has no root element.");
            AddElementGrid(document.Root, 0);
        }
        catch (Exception exception) { HandleFailure(exception, "Open XML document"); }
    }

    private void AddElementGrid(XElement element, int depth)
    {
        var level = new Panel { Width = 390, Height = Math.Max(350, Height - 150), Margin = new Padding(4) };
        var label = new Label { Dock = DockStyle.Top, Height = 28, Text = $"Element: {element.Name}", TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 9, FontStyle.Bold) };
        var grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, RowHeadersVisible = false };
        level.Controls.Add(grid);
        level.Controls.Add(label);
        grid.Columns.Add("Kind", "Kind");
        grid.Columns.Add("Name", "Name");
        grid.Columns.Add("Value", "Value");
        foreach (XAttribute attribute in element.Attributes())
        {
            int row = grid.Rows.Add("Attribute", attribute.Name.LocalName, attribute.Value);
            grid.Rows[row].DefaultCellStyle.BackColor = Color.FromArgb(255, 242, 204);
        }
        foreach (XElement child in element.Elements())
        {
            int row = grid.Rows.Add("Element", child.Name.LocalName, child.HasElements ? $"{child.Elements().Count()} nested element(s)" : child.Value.Trim());
            grid.Rows[row].Tag = child;
        }
        if (!string.IsNullOrWhiteSpace(element.Nodes().OfType<XText>().FirstOrDefault()?.Value) && !element.HasElements)
            grid.Rows.Add("Text", "#text", element.Value.Trim());
        grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0 || grid.Rows[e.RowIndex].Cells[0].Value as string != "Element") return;
            if (grid.Rows[e.RowIndex].Tag is not XElement child) return;
            foreach (Control branch in _nestedGrids.Controls.Cast<Control>().Skip(depth + 1).ToArray())
            {
                _nestedGrids.Controls.Remove(branch);
                branch.Dispose();
            }
            AddElementGrid(child, depth + 1);
        };
        _nestedGrids.Controls.Add(level);
    }
}
