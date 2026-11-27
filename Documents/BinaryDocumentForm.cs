using Desktop.WinForms;

namespace KatjeCompiler.Documents;

public sealed class BinaryDocumentForm : SharedFileDocumentForm
{
    private readonly TextBox _hex = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, WordWrap = false, ScrollBars = ScrollBars.Both, Font = new Font("Consolas", 10) };

    public BinaryDocumentForm(string path, Action<Exception, string> exceptionReporter) : base(path, exceptionReporter, "Binary")
    {
        var tabs = CreateTabs();
        var page = new TabPage("Hex preview");
        page.Controls.Add(_hex);
        tabs.TabPages.Add(page);
        AddPropertiesTab(tabs);
        Controls.Add(tabs);
        Shown += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            _hex.Text = await BinaryFilePreview.ReadHexAsync(FilePath);
        }
        catch (Exception exception) { HandleFailure(exception, "Open binary document"); }
    }
}
