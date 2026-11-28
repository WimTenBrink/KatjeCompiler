namespace KatjeCompiler.Documents;

using KatjeCompiler.UI;

public static class CompilerDocumentService
{
    private static readonly HashSet<string> SourceExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cs", ".js", ".mjs", ".ts", ".jsx", ".tsx", ".py", ".java", ".go", ".rs", ".cpp", ".h", ".ps1", ".sh", ".css",
        ".sql", ".ini", ".yaml", ".yml", ".toml", ".f77", ".f", ".alg", ".4th", ".forth", ".b", ".bcpl", ".awk", ".lisp", ".lsp",
        ".cob", ".cbl", ".plm", ".mod", ".rat", ".r", ".tcl", ".s", ".asm", ".ll", ".inc", ".def", ".map", ".lst", ".sym",
        ".scm", ".st", ".ob", ".m3", ".sim", ".adb", ".e", ".ml", ".hs", ".erl", ".ex", ".d", ".nim", ".cr", ".rb",
        ".ijs", ".apl", ".k", ".pl", ".gs", ".bf", ".brainfuck"
    };

    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".log", ".md", ".markdown", ".csv", ".tsv", ".html", ".htm", ".xml", ".xsd", ".xsl", ".json", ".jsonc"
    };

    public static Form OpenFile(Form owner, string path, WindowLayoutService layout, Action<Exception, string> exceptionReporter)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(exceptionReporter);

        string fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath)) throw new FileNotFoundException("The selected file was not found.", fullPath);
        Form mdiOwner = owner.IsMdiContainer ? owner : owner.MdiParent
            ?? throw new InvalidOperationException("Documents must be opened from an MDI workspace.");

        Form? existing = mdiOwner.MdiChildren.FirstOrDefault(form =>
            form is SharedFileDocumentForm && form.Tag is string existingPath &&
            string.Equals(existingPath, fullPath, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            existing.Activate();
            return existing;
        }

        string extension = Path.GetExtension(fullPath);
        Form document = extension.ToLowerInvariant() switch
        {
            ".json" or ".jsonc" => new JsonDocumentForm(fullPath, exceptionReporter, layout),
            ".xml" or ".xsd" or ".xsl" => new XmlDocumentForm(fullPath, exceptionReporter),
            _ when TextExtensions.Contains(extension) => new TextDocumentForm(fullPath, exceptionReporter, syntaxHighlighting: false),
            _ when SourceExtensions.Contains(extension) => new TextDocumentForm(fullPath, exceptionReporter, syntaxHighlighting: true),
            _ => new BinaryDocumentForm(fullPath, exceptionReporter)
        };

        document.Tag = fullPath;
        document.MdiParent = mdiOwner;
        string typeName = document.GetType().Name;
        layout.RestoreAndTrack(document, $"{typeName}:{fullPath}", sharedSizeKey: typeName);
        document.Show();
        document.Activate();
        Log.Information("Action {Action}: opened {DocumentType} for {FileName}", "Open file", typeName, Path.GetFileName(fullPath));
        return document;
    }
}
