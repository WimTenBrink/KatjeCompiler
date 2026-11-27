using Desktop.WinForms;

namespace KatjeCompiler.Documents;

public sealed class JsonDocumentForm : SharedFileDocumentForm
{
    private readonly TreeView _tree = new() { Dock = DockStyle.Fill, HideSelection = false };
    private readonly TextBox _content = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, WordWrap = false, ScrollBars = ScrollBars.Both, Font = new Font("Consolas", 10) };
    private JsonDocument? _document;

    public JsonDocumentForm(string path, Action<Exception, string> exceptionReporter, WindowLayoutService layout) : base(path, exceptionReporter, "JSON")
    {
        ArgumentNullException.ThrowIfNull(layout);
        var tabs = CreateTabs();
        var page = new TabPage("JSON tree");
        var split = new SplitContainer
        {
            Size = new Size(900, 600),
            Dock = DockStyle.Fill,
            Panel1MinSize = 150,
            Panel2MinSize = 250
        };
        split.Panel1.Controls.Add(_tree);
        split.Panel2.Controls.Add(_content);
        page.Controls.Add(split);
        tabs.TabPages.Add(page);
        AddPropertiesTab(tabs);
        Controls.Add(tabs);
        layout.TrackSplitterDistance(this, split, $"{nameof(JsonDocumentForm)}.Tree", 340);
        _tree.AfterSelect += (_, e) =>
        {
            if (e.Node?.Tag is JsonElement element) _content.Text = JsonSerializer.Serialize(element, new JsonSerializerOptions { WriteIndented = true });
        };
        _tree.NodeMouseClick += (_, e) =>
        {
            if (e.Node is not TreeNode node) return;
            _tree.SelectedNode = node;
            if (_tree.HitTest(e.Location).Location == TreeViewHitTestLocations.Label) node.Expand();
        };
        Shown += async (_, _) => await LoadAsync();
        FormClosed += (_, _) => _document?.Dispose();
    }

    private async Task LoadAsync()
    {
        try
        {
            byte[] bytes = await File.ReadAllBytesAsync(FilePath);
            _document = JsonDocument.Parse(bytes, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            TreeNode root = CreateNode("$", _document.RootElement);
            _tree.Nodes.Add(root);
            root.Expand();
            _tree.SelectedNode = root;
            _content.Text = JsonSerializer.Serialize(_document.RootElement, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception exception) { HandleFailure(exception, "Open JSON document"); }
    }

    private static TreeNode CreateNode(string name, JsonElement element)
    {
        var node = new TreeNode(name) { Tag = element };
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (JsonProperty property in element.EnumerateObject()) node.Nodes.Add(CreateNode(property.Name, property.Value));
                break;
            case JsonValueKind.Array:
                int index = 0;
                foreach (JsonElement item in element.EnumerateArray()) node.Nodes.Add(CreateNode($"[{index++}]", item));
                break;
            default:
                node.Text = $"{name}: {element.ToString()}";
                break;
        }
        return node;
    }
}
