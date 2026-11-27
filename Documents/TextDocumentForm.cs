using Desktop.WinForms;

namespace KatjeCompiler.Documents;

public sealed class TextDocumentForm : SharedFileDocumentForm
{
    private static readonly Regex TokenPattern = new("""<!--[\s\S]*?-->|<[/?][A-Za-z][^>]*>|//.*?$|/\*[\s\S]*?\*/|"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*'|\b(?:abstract|as|async|await|bool|break|case|catch|class|const|continue|def|else|enum|export|false|for|foreach|function|if|import|in|interface|let|namespace|new|null|private|protected|public|return|static|string|struct|this|throw|true|try|using|var|void|while|yield)\b""", RegexOptions.Compiled | RegexOptions.Multiline | RegexOptions.IgnoreCase);
    private readonly bool _syntaxHighlighting;
    private readonly RichTextBox _text = new() { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false, ScrollBars = RichTextBoxScrollBars.Both, Font = new Font("Consolas", 10) };

    public TextDocumentForm(string path, Action<Exception, string> exceptionReporter, bool syntaxHighlighting) : base(path, exceptionReporter, "Text")
    {
        _syntaxHighlighting = syntaxHighlighting;
        var tabs = CreateTabs();
        var page = new TabPage("Text");
        page.Controls.Add(_text);
        tabs.TabPages.Add(page);
        AddPropertiesTab(tabs);
        Controls.Add(tabs);
        Shown += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            string text = await File.ReadAllTextAsync(FilePath);
            _text.Text = text.Replace("\r\n", "\n", StringComparison.Ordinal)
                .Replace('\r', '\n').Replace("\n", "\r\n", StringComparison.Ordinal);
            if (!_syntaxHighlighting || _text.TextLength > 1_000_000) return;
            foreach (Match match in TokenPattern.Matches(_text.Text))
            {
                _text.Select(match.Index, match.Length);
                _text.SelectionColor = match.Value.StartsWith("//", StringComparison.Ordinal) || match.Value.StartsWith("/*", StringComparison.Ordinal) ? Color.ForestGreen :
                    match.Value.StartsWith('"') || match.Value.StartsWith('\'') ? Color.Firebrick : Color.MediumBlue;
            }
            _text.Select(0, 0);
            _text.SelectionColor = SystemColors.WindowText;
        }
        catch (Exception exception) { HandleFailure(exception, "Open text document"); }
    }
}
