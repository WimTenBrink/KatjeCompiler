namespace KatjeCompiler.Forms;

public sealed class ProjectFilesPage : UserControl
{
    private sealed record ProjectFileEntry(string Path, bool IsDirectory, IReadOnlyList<ProjectFileEntry> Children);
    private sealed record ProjectFileIndex(ProjectFileEntry Root, int FileCount, int DirectoryCount);

    private readonly AiTaskQueueService _tasks;
    private readonly Func<CancellationToken, Task<string>> _resolveProjectRoot;
    private readonly Action<string> _openFile;
    private readonly Action<Exception, string> _report;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly TreeView _tree = new() { Dock = DockStyle.Fill, HideSelection = false, ShowNodeToolTips = true };
    private readonly ToolStripStatusLabel _status = new("Select Refresh to index project files.") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private CancellationTokenSource? _refreshCancellation;

    public ProjectFilesPage(AiTaskQueueService tasks, Func<CancellationToken, Task<string>> resolveProjectRoot,
        Action<string> openFile, Action<Exception, string> report)
    {
        Dock = DockStyle.Fill;
        _tasks = tasks;
        _resolveProjectRoot = resolveProjectRoot;
        _openFile = openFile;
        _report = report;

        var images = new ImageList();
        images.Images.Add("Folder", SystemIcons.WinLogo.ToBitmap());
        images.Images.Add("File", SystemIcons.Application.ToBitmap());
        _tree.ImageList = images;
        _tree.NodeMouseDoubleClick += (_, args) => OpenNode(args.Node);
        _tree.KeyDown += (_, args) =>
        {
            if (args.KeyCode == Keys.F5)
            {
                _ = RefreshAsync(_lifetime.Token);
                args.Handled = true;
                args.SuppressKeyPress = true;
                return;
            }
            if (args.KeyCode != Keys.Enter) return;
            OpenNode(_tree.SelectedNode);
            args.Handled = true;
        };

        var commands = new ToolStrip { Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden };
        commands.Items.Add(new ToolStripButton("Refresh", null, async (_, _) => await RefreshAsync(_lifetime.Token))
        {
            ToolTipText = "Re-index all files and folders in this project"
        });
        commands.Items.Add(new ToolStripButton("Open", null, (_, _) => OpenNode(_tree.SelectedNode))
        {
            ToolTipText = "Open the selected file in a separate document"
        });

        var status = new StatusStrip();
        status.Items.Add(_status);
        Controls.Add(_tree);
        Controls.Add(status);
        Controls.Add(commands);
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        if (keyData == Keys.F5)
        {
            _ = RefreshAsync(_lifetime.Token);
            return true;
        }
        return base.ProcessCmdKey(ref message, keyData);
    }

    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        _refreshCancellation?.Cancel();
        _refreshCancellation?.Dispose();
        CancellationTokenSource refresh = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        _refreshCancellation = refresh;
        _status.Text = "Indexing project files...";

        try
        {
            ProjectFileIndex index = await _tasks.Enqueue("Index project files", async context =>
            {
                string root = await _resolveProjectRoot(context.CancellationToken).ConfigureAwait(false);
                context.AddMessage("System", $"Indexing project folder: {root}");
                ProjectFileIndex result = IndexProject(root, context.CancellationToken,
                    (files, directories) => context.AddMessage("System", $"Scanned {files:N0} files and {directories:N0} folders..."));
                context.AddMessage("System", $"Indexed {result.FileCount:N0} files and {result.DirectoryCount:N0} folders.");
                return result;
            }, refresh.Token);

            if (IsDisposed || refresh.IsCancellationRequested) return;
            PopulateTree(index.Root);
            _status.Text = $"{index.FileCount:N0} files, {index.DirectoryCount:N0} folders — double-click a file or press Enter to open it.";
            Log.Information("Action {Action}: indexed {FileCount} files and {DirectoryCount} folders at {ProjectPath}",
                "Index project files", index.FileCount, index.DirectoryCount, index.Root.Path);
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed && !Disposing && !refresh.IsCancellationRequested)
                _status.Text = "Project file indexing was cancelled.";
        }
        catch (Exception exception)
        {
            if (!IsDisposed && !Disposing)
            {
                _status.Text = "Could not index project files.";
                _report(exception, "Index project files");
            }
        }
        finally
        {
            if (ReferenceEquals(_refreshCancellation, refresh)) _refreshCancellation = null;
            refresh.Dispose();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _lifetime.Cancel();
            _refreshCancellation?.Cancel();
            _refreshCancellation?.Dispose();
            _lifetime.Dispose();
            _tree.ImageList?.Dispose();
        }
        base.Dispose(disposing);
    }

    private static ProjectFileIndex IndexProject(string root, CancellationToken cancellationToken, Action<int, int> reportProgress)
    {
        string fullRoot = Path.GetFullPath(root);
        int files = 0;
        int directories = 0;
        ProjectFileEntry entry = ReadDirectory(fullRoot, cancellationToken, ref files, ref directories, reportProgress);
        return new ProjectFileIndex(entry, files, directories);
    }

    private static ProjectFileEntry ReadDirectory(string path, CancellationToken cancellationToken,
        ref int fileCount, ref int directoryCount, Action<int, int> reportProgress)
    {
        cancellationToken.ThrowIfCancellationRequested();
        directoryCount++;
        var children = new List<ProjectFileEntry>();
        foreach (string childPath in Directory.EnumerateFileSystemEntries(path)
                     .OrderBy(child => Path.GetFileName(child), StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            FileAttributes attributes = File.GetAttributes(childPath);
            bool isDirectory = (attributes & FileAttributes.Directory) != 0;
            if (isDirectory)
            {
                IReadOnlyList<ProjectFileEntry> descendants = (attributes & FileAttributes.ReparsePoint) == 0
                    ? ReadDirectory(childPath, cancellationToken, ref fileCount, ref directoryCount, reportProgress).Children
                    : [];
                children.Add(new ProjectFileEntry(childPath, true, descendants));
            }
            else
            {
                fileCount++;
                children.Add(new ProjectFileEntry(childPath, false, []));
            }
            if ((fileCount + directoryCount) % 500 == 0) reportProgress(fileCount, directoryCount);
        }

        return new ProjectFileEntry(path, true, children.OrderByDescending(child => child.IsDirectory)
            .ThenBy(child => Path.GetFileName(child.Path), StringComparer.OrdinalIgnoreCase).ToArray());
    }

    private void PopulateTree(ProjectFileEntry root)
    {
        _tree.BeginUpdate();
        try
        {
            _tree.Nodes.Clear();
            TreeNode rootNode = CreateNode(root);
            _tree.Nodes.Add(rootNode);
            rootNode.Expand();
        }
        finally
        {
            _tree.EndUpdate();
        }
    }

    private static TreeNode CreateNode(ProjectFileEntry entry)
    {
        string name = Path.GetFileName(entry.Path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrEmpty(name)) name = entry.Path;
        var node = new TreeNode(name)
        {
            Tag = entry,
            ToolTipText = entry.Path,
            ImageKey = entry.IsDirectory ? "Folder" : "File",
            SelectedImageKey = entry.IsDirectory ? "Folder" : "File"
        };
        foreach (ProjectFileEntry child in entry.Children) node.Nodes.Add(CreateNode(child));
        return node;
    }

    private void OpenNode(TreeNode? node)
    {
        if (node?.Tag is ProjectFileEntry { IsDirectory: false } entry)
            _openFile(entry.Path);
    }
}
