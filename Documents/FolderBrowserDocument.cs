using Desktop.WinForms;

namespace KatjeCompiler.Documents;

public sealed class FolderBrowserDocument : Form
{
    private readonly Action<string> _openFile;
    private readonly Action<string> _openFolder;
    private readonly Action<Exception, string> _report;
    private readonly Func<string, ContextMenuStrip?>? _folderMenuFactory;
    private readonly Func<string, ContextMenuStrip?>? _fileMenuFactory;
    private readonly Action<string>? _addToFavorites;
    private readonly Func<CancellationToken, Task<IReadOnlyList<KeyValuePair<string, string>>>>? _favoritesProvider;
    private readonly Func<CancellationToken, Task<IReadOnlyList<string>>>? _serverProvider;
    private readonly Action? _openFavoritesManager;
    private readonly Action? _openServerSettings;
    private readonly string? _initialFolder;
    private readonly Action<string>? _folderSelectionChanged;
    private readonly Func<CancellationToken, Task<IReadOnlyList<KatjeCompilerFileCleanupRule>>>? _cleanupRulesProvider;
    private readonly FlowLayoutPanel _favoriteItems = new() { Dock = DockStyle.Fill, WrapContents = false, AutoScroll = true, FlowDirection = FlowDirection.LeftToRight };
    private readonly ComboBox _specialFolders = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    private readonly ComboBox _serverAddress = new()
    {
        DropDownStyle = ComboBoxStyle.DropDown,
        Width = 190,
        AutoCompleteMode = AutoCompleteMode.SuggestAppend,
        AutoCompleteSource = AutoCompleteSource.ListItems,
        AccessibleDescription = "Select a discovered server or type a server name, IP address, or \\\\server\\share path."
    };
    private readonly TreeView _tree = new() { Dock = DockStyle.Fill, HideSelection = false, ShowNodeToolTips = true };
    private readonly CheckboxOnlyListView _list = new() { Dock = DockStyle.Fill, View = View.Details, CheckBoxes = true, FullRowSelect = true, HideSelection = false, ShowItemToolTips = true };
    private readonly ImageList _icons = new() { ImageSize = new Size(20, 20), ColorDepth = ColorDepth.Depth32Bit };
    private readonly CheckBox _hidden = new() { Text = "Show hidden", AutoSize = true };
    private readonly CheckBox _system = new() { Text = "Show system", AutoSize = true };
    private readonly ComboBox _typeFilter = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    private readonly ToolStripStatusLabel _status = new("Ready") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly CancellationTokenSource _lifetime = new();
    private string? _selectedFolder;
    private string? _hoveredImagePath;
    private CancellationTokenSource? _thumbnailLoadCancellation;
    private ImageThumbnailToolTip? _thumbnailPopup;
    private int _refreshId;
    private int _sortColumn = -1;
    private bool _sortAscending = true;

    public FolderBrowserDocument(WindowLayoutService layout, Action<string> openFile, Action<string> openFolder,
        Action<Exception, string>? exceptionReporter = null,
        Func<string, ContextMenuStrip?>? folderMenuFactory = null,
        Func<string, ContextMenuStrip?>? fileMenuFactory = null,
        Action<string>? addToFavorites = null,
        Func<CancellationToken, Task<IReadOnlyList<KeyValuePair<string, string>>>>? favoritesProvider = null,
        Func<CancellationToken, Task<IReadOnlyList<string>>>? serverProvider = null,
        Action? openFavoritesManager = null,
        Action? openServerSettings = null,
        string? initialFolder = null,
        Action<string>? folderSelectionChanged = null,
        Func<CancellationToken, Task<IReadOnlyList<KatjeCompilerFileCleanupRule>>>? cleanupRulesProvider = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        _openFile = openFile ?? throw new ArgumentNullException(nameof(openFile));
        _openFolder = openFolder ?? throw new ArgumentNullException(nameof(openFolder));
        _report = exceptionReporter ?? ((exception, action) => Log.Error(exception, "Action {Action} failed", action));
        _folderMenuFactory = folderMenuFactory;
        _fileMenuFactory = fileMenuFactory;
        _addToFavorites = addToFavorites;
        _favoritesProvider = favoritesProvider;
        _serverProvider = serverProvider;
        _openFavoritesManager = openFavoritesManager;
        _openServerSettings = openServerSettings;
        _initialFolder = initialFolder;
        _folderSelectionChanged = folderSelectionChanged;
        _cleanupRulesProvider = cleanupRulesProvider;
        Text = "Folder Browser";
        Size = new Size(1200, 800);
        MinimumSize = new Size(760, 500);
        _icons.Images.Add("drive", SystemIcons.WinLogo);
        _icons.Images.Add("network", SystemIcons.Application);
        _icons.Images.Add("folder", SystemIcons.WinLogo);
        _icons.Images.Add("file", SystemIcons.Application);
        _tree.ImageList = _icons;
        _list.SmallImageList = _icons;
        _tree.SelectedImageKey = "folder";

        var split = new SplitContainer { Size = new Size(1200, 700), Dock = DockStyle.Fill, Orientation = Orientation.Vertical, Panel1MinSize = 180, Panel2MinSize = 360 };
        split.Panel1.Controls.Add(_tree);
        split.Panel2.Controls.Add(_list);
        var tools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(6) };
        Button serverSettings = CreateButton("Server settings...", (_, _) => _openServerSettings?.Invoke());
        serverSettings.Enabled = _openServerSettings is not null;
        Button cleanup = CreateButton("Clean garbage files", async (_, _) => await CleanGarbageFilesAsync());
        cleanup.Enabled = _cleanupRulesProvider is not null;
        cleanup.AccessibleDescription = "Delete files matching enabled garbage-file rules from the currently selected folder only.";
        tools.Controls.AddRange([_hidden, _system, new Label { Text = "File type:", AutoSize = true, Margin = new Padding(10, 5, 2, 0) }, _typeFilter,
            CreateColumnSelector(_list), CreateButton("Select all", (_, _) => SetAllChecked(true)),
            CreateButton("Unselect all", (_, _) => SetAllChecked(false)), CreateButton("Refresh", async (_, _) => await ReloadTreeAsync()), cleanup,
            new Label { Text = "Special folders:", AutoSize = true, Margin = new Padding(10, 5, 2, 0) }, _specialFolders,
            new Label { Text = "Server:", AutoSize = true, Margin = new Padding(10, 5, 2, 0) }, _serverAddress,
            CreateButton("Find servers", async (_, _) => await DiscoverNetworkServersAsync()),
            CreateButton("Connect", async (_, _) => await ConnectToServerAsync()), serverSettings]);
        PopulateSpecialFolders();
        _specialFolders.SelectedIndexChanged += async (_, _) => await NavigateToSpecialFolderAsync();
        _serverAddress.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await ConnectToServerAsync();
            }
        };
        _typeFilter.Items.AddRange(["All types", "Images", "3D Models", "Documents", "Video", "Audio", "Archives", "Code", "Other"]);
        _typeFilter.SelectedIndex = 0;
        var favoriteBar = new Panel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(4, 2, 4, 2) };
        var favoriteLabel = new Label { Text = "Favorites", AutoSize = true, Dock = DockStyle.Left, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(2, 0, 8, 0) };
        var manageFavorites = CreateButton("Manage...", (_, _) => _openFavoritesManager?.Invoke());
        manageFavorites.Dock = DockStyle.Right;
        manageFavorites.Enabled = _openFavoritesManager is not null;
        favoriteBar.Controls.Add(_favoriteItems);
        favoriteBar.Controls.Add(manageFavorites);
        favoriteBar.Controls.Add(favoriteLabel);
        var status = new StatusStrip();
        status.Items.Add(_status);
        var browse = new TabPage("Browse");
        browse.Controls.Add(split);
        browse.Controls.Add(favoriteBar);
        browse.Controls.Add(tools);
        browse.Controls.Add(status);
        var about = new TabPage("About");
        about.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(18),
            Text = "Browse local, removable, and mapped network drives in the folder tree. The Favorites bar shows saved folder shortcuts; selecting one navigates this tree and collapses unrelated branches. Use Manage to organize favorites into pages. Use Special folders for common Windows locations. The editable Server dropdown is populated from your configured servers and may be supplemented by Windows network discovery. Select a server or type a DNS name, IP, or UNC server/share path, then Connect. Use Find servers to refresh discovery, and Server settings to add or remove servers manually. The default list includes 192.168.178.120, 192.168.178.130, 192.168.178.140, katje-fs, and foxboom-fs. Network discovery depends on Windows visibility and permissions. Share listing uses Windows server-share enumeration and falls back to network-resource enumeration. If both methods are denied, enter a full UNC path such as \\\\server\\share to open a known share directly using your Windows account. The adjacent file list groups entries by folder or file category. Hover over an image file to preview it as a 400-pixel-high thumbnail; the image-only preview closes after 15 seconds, when you move to another file, when the list loses focus, or when the document is deactivated. Use Clean garbage files to delete enabled filename-rule matches from the selected folder only; configure rules in Tools > Garbage File Cleanup Settings. Use the filters to include hidden/system entries or limit file types. Select or clear all checkboxes with the list actions, and drag checked files to another browser document to copy or move them. Right-click a folder to add it to Favorites. Double-click a file to open its dedicated document and double-click a folder to open a separate file browser."
        });
        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.AddRange([browse, about]);
        Controls.Add(tabs);
        _list.Columns.Add("Name", 270);
        _list.Columns.Add("Type", 95);
        _list.Columns.Add("Size", 100, HorizontalAlignment.Right);
        _list.Columns.Add("Modified", 155);
        _list.Columns.Add("Created", 155);
        _list.Columns.Add("Attributes", 110);
        _list.Columns.Add("Path", 240);
        foreach (ColumnHeader column in _list.Columns)
            column.Width = column.Text switch { "Name" => 270, "Type" => 95, "Size" => 100, "Modified" => 155, _ => 0 };
        _list.ColumnClick += (_, e) => SortList(e.Column);
        _tree.BeforeExpand += async (_, e) => { if (e.Node is TreeNode node) await LoadChildrenAsync(node); };
        _tree.AfterSelect += async (_, e) =>
        {
            if (e.Node is TreeNode node && node.Tag is string path)
            {
                _selectedFolder = path;
                _folderSelectionChanged?.Invoke(path);
                node.SelectedImageIndex = node.ImageIndex;
                CollapseUnrelatedBranches(node);
                node.Expand();
                await RefreshAsync();
            }
        };
        _tree.NodeMouseDoubleClick += (_, e) => { if (e.Node is TreeNode node && node.Tag is string path && Directory.Exists(path)) _openFolder(path); };
        _list.ItemActivate += (_, _) => OpenSelected();
        _list.ItemDrag += (_, e) => BeginFileDrag(e);
        _list.AllowDrop = true;
        _list.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy | DragDropEffects.Move : DragDropEffects.None;
        _list.DragDrop += (_, e) => ReceiveFiles(e);
        _tree.AllowDrop = true;
        _tree.DragEnter += (_, e) => SetTreeDropEffect(e);
        _tree.DragOver += (_, e) => SetTreeDropEffect(e);
        _tree.DragDrop += (_, e) => ReceiveFilesOnTree(e);
        _list.LostFocus += (_, _) => HideImageHoverPreview();
        Deactivate += (_, _) => HideImageHoverPreview();
        VisibleChanged += (_, _) => { if (!Visible) HideImageHoverPreview(); };
        _list.MouseMove += OnFileListMouseMove;
        _list.MouseUp += OnListMouseUp;
        _tree.MouseUp += OnTreeMouseUp;
        _hidden.CheckedChanged += async (_, _) => await ReloadTreeAsync();
        _system.CheckedChanged += async (_, _) => await ReloadTreeAsync();
        _typeFilter.SelectedIndexChanged += async (_, _) => await RefreshAsync();
        Shown += async (_, _) =>
        {
            SetInitialSplitter(split);
            PopulateDrives();
            if (_tree.Nodes.Count > 0) _tree.SelectedNode = _tree.Nodes[0];
            await LoadConfiguredServersAsync();
            if (!string.IsNullOrWhiteSpace(_initialFolder) && Directory.Exists(_initialFolder))
            {
                try { await NavigateToFolderAsync(_initialFolder); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or Win32Exception)
                {
                    _status.Text = $"Could not restore the last folder: {exception.Message}";
                    _report(exception, "Restore last Folder Browser location");
                }
            }
            await RefreshFavoritesAsync();
        };
        split.SizeChanged += (_, _) => SetSplitter(split, 0.30);
        layout.TrackSplitterDistance(this, split, nameof(FolderBrowserDocument) + ".Folders", 300);
        FileTransferNotifications.Completed += OnFileTransferCompleted;
        FormClosed += (_, _) =>
        {
            FileTransferNotifications.Completed -= OnFileTransferCompleted;
            HideImageHoverPreview();
            _lifetime.Cancel();
            _lifetime.Dispose();
            _icons.Dispose();
        };
    }

    private sealed record SpecialFolderOption(string Name, string Path)
    {
        public override string ToString() => Name;
    }

    private static Button CreateButton(string label, EventHandler handler)
    {
        var button = new Button { Text = label, AutoSize = true };
        button.Click += handler;
        return button;
    }

    private void PopulateSpecialFolders()
    {
        string[] preferred = ["UserProfile", "Desktop", "DesktopDirectory", "Personal", "MyDocuments", "Downloads", "MyPictures", "MyMusic", "MyVideos", "Favorites", "CommonDocuments"];
        string[] preferredLabels = ["User profile", "Desktop", "Documents", "Downloads", "Pictures", "Music", "Videos", "Favorites", "Public documents"];
        var order = preferredLabels.Select((name, index) => (name, index)).ToDictionary(item => item.name, item => item.index, StringComparer.OrdinalIgnoreCase);
        var options = Enum.GetNames<Environment.SpecialFolder>()
            .Select(name => (Name: name, Folder: Enum.Parse<Environment.SpecialFolder>(name)))
            .Select(item => new SpecialFolderOption(GetSpecialFolderLabel(item.Name), Environment.GetFolderPath(item.Folder)))
            .Where(item => !string.IsNullOrWhiteSpace(item.Path) && Directory.Exists(item.Path))
            .GroupBy(item => Path.GetFullPath(item.Path), StringComparer.OrdinalIgnoreCase)
            .Select(group => group.OrderBy(item => Array.FindIndex(preferred, name => string.Equals(GetSpecialFolderLabel(name), item.Name, StringComparison.OrdinalIgnoreCase)))
                .ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).First())
            .OrderBy(item => order.GetValueOrDefault(item.Name, 100))
            .ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase);
        foreach (SpecialFolderOption option in options) _specialFolders.Items.Add(option);
    }

    private static string GetSpecialFolderLabel(string name) => name switch
    {
        "UserProfile" => "User profile",
        "Desktop" or "DesktopDirectory" => "Desktop",
        "Personal" or "MyDocuments" => "Documents",
        "MyPictures" => "Pictures",
        "MyMusic" => "Music",
        "MyVideos" => "Videos",
        "CommonDocuments" => "Public documents",
        _ => name
    };

    private async Task NavigateToSpecialFolderAsync()
    {
        if (_specialFolders.SelectedItem is not SpecialFolderOption option) return;
        try
        {
            await RestoreFolderSelectionAsync(option.Path);
            if (_tree.SelectedNode?.Tag is not string selected || !string.Equals(selected, option.Path, StringComparison.OrdinalIgnoreCase))
                throw new DirectoryNotFoundException($"The special folder could not be located in the tree: {option.Path}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _status.Text = $"Could not open {option.Name}: {exception.Message}";
            _report(exception, "Open special folder");
        }
    }

    public async Task RefreshFavoritesAsync()
    {
        if (_favoritesProvider is null) return;
        try
        {
            IReadOnlyList<KeyValuePair<string, string>> favorites = await _favoritesProvider(_lifetime.Token);
            if (IsDisposed) return;
            foreach (Control control in _favoriteItems.Controls.Cast<Control>().ToArray()) control.Dispose();
            _favoriteItems.Controls.Clear();
            if (favorites.Count == 0)
            {
                _favoriteItems.Controls.Add(new Label { Text = "No folder favorites saved", AutoSize = true, Padding = new Padding(4, 6, 4, 0) });
                return;
            }
            foreach (KeyValuePair<string, string> favorite in favorites)
            {
                Button button = CreateButton(favorite.Key, async (_, _) => await OpenFavoriteAsync(favorite.Value));
                button.AccessibleDescription = favorite.Value;
                button.Margin = new Padding(2, 1, 2, 1);
                _favoriteItems.Controls.Add(button);
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception)
        {
            _status.Text = $"Could not load folder favorites: {exception.Message}";
            _report(exception, "Load folder favorites bar");
        }
    }

    private async Task OpenFavoriteAsync(string path)
    {
        try { await NavigateToFolderAsync(path); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or Win32Exception)
        {
            _status.Text = $"Could not open favorite: {exception.Message}";
            _report(exception, "Open folder favorite");
        }
    }

    public async Task LoadConfiguredServersAsync()
    {
        if (_serverProvider is null) return;
        try
        {
            IReadOnlyList<string> configured = await _serverProvider(_lifetime.Token);
            if (IsDisposed) return;
            ReplaceServerSuggestions(configured.Select(server => $@"\\{server}"));
            _status.Text = $"Loaded {configured.Count:N0} configured server(s). Select one or type a server/share path.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException)
        {
            _status.Text = $"Could not load network server settings: {exception.Message}";
            _report(exception, "Load network server settings");
        }
    }

    private async Task DiscoverNetworkServersAsync()
    {
        _status.Text = "Searching Windows network discovery...";
        try
        {
            IReadOnlyList<string> configured = _serverProvider is null ? [] : await _serverProvider(_lifetime.Token);
            string[] discovered;
            try
            {
                discovered = await Task.Run(() => BrowserFileSystem.DiscoverNetworkServers(_lifetime.Token), _lifetime.Token);
            }
            catch (Win32Exception exception)
            {
                discovered = [];
                Log.Warning(exception, "Windows network discovery could not list servers");
                _status.Text = $"Windows did not report servers ({exception.Message}); showing configured servers instead.";
            }
            if (IsDisposed) return;
            string[] suggestions = configured.Select(server => $@"\\{server}").Concat(discovered)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            ReplaceServerSuggestions(suggestions);
            if (discovered.Length > 0)
                _status.Text = $"Windows found {discovered.Length:N0} server(s); {configured.Count:N0} configured server(s) are also listed.";
            else if (configured.Count > 0)
                _status.Text = $"Windows network discovery found none; showing {configured.Count:N0} configured server(s).";
            else
                _status.Text = "Windows network discovery found no servers; use Server settings to add them manually.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            _status.Text = $"Could not load configured servers: {exception.Message}";
            _report(exception, "Find network servers");
        }
    }

    private void ReplaceServerSuggestions(IEnumerable<string> servers)
    {
        string currentText = _serverAddress.Text;
        _serverAddress.BeginUpdate();
        try
        {
            _serverAddress.Items.Clear();
            _serverAddress.Items.AddRange(servers.Distinct(StringComparer.OrdinalIgnoreCase).Cast<object>().ToArray());
        }
        finally { _serverAddress.EndUpdate(); }
        _serverAddress.Text = currentText;
    }

    public async Task NavigateToFolderAsync(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (_tree.Nodes.Count == 0) PopulateDrives();
        string normalized = path.StartsWith("\\\\", StringComparison.Ordinal) ? path.TrimEnd('\\') : Path.GetFullPath(path);
        await RestoreFolderSelectionAsync(path);
        if (_tree.SelectedNode?.Tag is not string selected ||
            !string.Equals(NormalizeFolderPath(selected), NormalizeFolderPath(normalized), StringComparison.OrdinalIgnoreCase))
            throw new DirectoryNotFoundException($"The favorite folder could not be located in the tree: {path}");
        await RefreshAsync();
        Activate();
    }

    private static string NormalizeFolderPath(string path) => path.StartsWith("\\\\", StringComparison.Ordinal)
        ? path.TrimEnd('\\')
        : Path.GetFullPath(path);

    private async Task ConnectToServerAsync()
    {
        string input = _serverAddress.Text.Trim().Trim('\\', '/');
        if (input.Length == 0) return;
        string[] segments = input.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length is < 1 or > 2)
        {
            var exception = new ArgumentException("Enter a server name/IP or a UNC server/share path.", nameof(input));
            _status.Text = exception.Message;
            _report(exception, "Connect to network server");
            return;
        }
        string server = segments[0];
        bool isIpv4 = IPAddress.TryParse(server, out IPAddress? address) && address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork;
        if (!isIpv4 && Uri.CheckHostName(server) != UriHostNameType.Dns)
        {
            var exception = new ArgumentException("Enter a server name/IP or a UNC server/share path.", nameof(input));
            _status.Text = exception.Message;
            _report(exception, "Connect to network server");
            return;
        }
        string serverPath = $"\\\\{server}";
        string? shareName = segments.Length == 2 ? segments[1] : null;
        try
        {
            TreeNode serverNode = await GetOrCreateServerNodeAsync(serverPath, loadChildren: false);
            TreeNode targetNode = serverNode;
            if (shareName is null)
            {
                await LoadChildrenAsync(serverNode);
                if (serverNode.Nodes.Cast<TreeNode>().Any(child => child.Text == "Unavailable"))
                {
                    _status.Text = $"Windows could not list shares on {server}. Enter a known UNC path such as \\\\{server}\\share, or manage servers in Server settings.";
                    return;
                }
            }
            else
            {
                string sharePath = Path.Combine(serverPath, shareName);
                foreach (TreeNode unavailable in serverNode.Nodes.Cast<TreeNode>().Where(child => child.Text == "Unavailable").ToArray())
                    unavailable.Remove();
                targetNode = GetOrCreateDirectoryNode(serverNode, sharePath, "network");
            }

            _tree.SelectedNode = targetNode;
            targetNode.Expand();
            await RefreshAsync();
            _status.Text = shareName is null ? $"Shares on {server}" : $"Browsing \\\\{server}\\{shareName}";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or Win32Exception)
        {
            _status.Text = $"Could not connect to {server}: {exception.Message}";
            _report(exception, "Connect to network server");
        }
    }

    private async Task<TreeNode> GetOrCreateServerNodeAsync(string serverPath, bool loadChildren = true)
    {
        TreeNode? node = _tree.Nodes.Cast<TreeNode>().FirstOrDefault(candidate =>
            candidate.Tag is string path && string.Equals(path, serverPath, StringComparison.OrdinalIgnoreCase));
        if (node is not null)
        {
            if (loadChildren) await LoadChildrenAsync(node);
            return node;
        }
        string serverName = serverPath.TrimStart('\\');
        node = new TreeNode(serverName, _icons.Images.IndexOfKey("network"), _icons.Images.IndexOfKey("network"))
        {
            Tag = serverPath,
            ToolTipText = serverPath
        };
        node.Nodes.Add(new TreeNode("Loading..."));
        _tree.Nodes.Add(node);
        if (loadChildren) await LoadChildrenAsync(node);
        return node;
    }

    private TreeNode GetOrCreateDirectoryNode(TreeNode parent, string path, string imageKey)
    {
        TreeNode? existing = parent.Nodes.Cast<TreeNode>().FirstOrDefault(candidate =>
            candidate.Tag is string current && string.Equals(NormalizeFolderPath(current), NormalizeFolderPath(path), StringComparison.OrdinalIgnoreCase));
        if (existing is not null) return existing;
        var node = new TreeNode(BrowserFileSystem.GetPathLeaf(path), _icons.Images.IndexOfKey(imageKey), _icons.Images.IndexOfKey(imageKey))
        {
            Tag = path,
            ToolTipText = path
        };
        node.Nodes.Add(new TreeNode("Loading..."));
        parent.Nodes.Add(node);
        return node;
    }

    private static void SetInitialSplitter(SplitContainer split) => SetSplitter(split, 0.30);

    private static void SetSplitter(SplitContainer split, double ratio)
    {
        if (split.IsDisposed || split.Width <= split.Panel1MinSize + split.Panel2MinSize + split.SplitterWidth) return;
        int distance = (int)Math.Round(split.ClientSize.Width * ratio);
        split.SplitterDistance = Math.Clamp(distance, split.Panel1MinSize, split.ClientSize.Width - split.Panel2MinSize - split.SplitterWidth);
    }

    private void PopulateDrives()
    {
        _tree.BeginUpdate();
        try
        {
            _tree.Nodes.Clear();
            foreach (string drivePath in Environment.GetLogicalDrives().OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var info = new DriveInfo(drivePath);
                    string label = drivePath;
                    string icon = info.DriveType == DriveType.Network ? "network" : "drive";
                    var node = new TreeNode(label, _icons.Images.IndexOfKey(icon), _icons.Images.IndexOfKey(icon))
                    {
                        Tag = drivePath,
                        ToolTipText = drivePath
                    };
                    node.Nodes.Add(new TreeNode("Loading..."));
                    _tree.Nodes.Add(node);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    Log.Debug(exception, "Drive {DrivePath} is unavailable", drivePath);
                }
            }
        }
        finally { _tree.EndUpdate(); }
    }

    private async Task ReloadTreeAsync()
    {
        string? selected = _selectedFolder;
        PopulateDrives();
        if (selected is not null) await RestoreFolderSelectionAsync(selected);
        if (_tree.SelectedNode is null && _tree.Nodes.Count > 0) _tree.SelectedNode = _tree.Nodes[0];
        await RefreshAsync();
    }

    private async Task RestoreFolderSelectionAsync(string path)
    {
        if (path.StartsWith("\\\\", StringComparison.Ordinal))
        {
            string[] segments = path.TrimStart('\\').Split('\\', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length == 0) return;
            string serverPath = $"\\\\{segments[0]}";
            TreeNode current = await GetOrCreateServerNodeAsync(serverPath, loadChildren: segments.Length == 1);
            for (int index = 1; index < segments.Length; index++)
            {
                if (index > 1) await LoadChildrenAsync(current);
                string expectedPath = Path.Combine(current.Tag as string ?? serverPath, segments[index]);
                TreeNode? next = current.Nodes.Cast<TreeNode>().FirstOrDefault(node =>
                    node.Tag is string nodePath && string.Equals(NormalizeFolderPath(nodePath), NormalizeFolderPath(expectedPath), StringComparison.OrdinalIgnoreCase));
                if (next is null && index == 1)
                {
                    foreach (TreeNode unavailable in current.Nodes.Cast<TreeNode>().Where(child => child.Text == "Unavailable").ToArray())
                        unavailable.Remove();
                    next = GetOrCreateDirectoryNode(current, expectedPath, "network");
                }
                if (next is null) return;
                current.Expand();
                current = next;
            }
            _tree.SelectedNode = current;
            return;
        }

        string? root = Path.GetPathRoot(path);
        TreeNode? local = _tree.Nodes.Cast<TreeNode>().FirstOrDefault(node =>
            node.Tag is string nodePath && string.Equals(nodePath, root, StringComparison.OrdinalIgnoreCase));
        if (local is null) return;
        string relative = Path.GetRelativePath(root!, path);
        if (relative != ".")
        {
            foreach (string segment in relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
            {
                await LoadChildrenAsync(local);
                TreeNode? next = local.Nodes.Cast<TreeNode>().FirstOrDefault(node =>
                    node.Tag is string nodePath && string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(nodePath)), segment, StringComparison.OrdinalIgnoreCase));
                if (next is null) return;
                local.Expand();
                local = next;
            }
        }
        _tree.SelectedNode = local;
    }

    private async Task LoadChildrenAsync(TreeNode node)
    {
        if (node.Tag is not string path || !node.Nodes.Cast<TreeNode>().Any(child => child.Text == "Loading...")) return;
        try
        {
            bool includeHidden = _hidden.Checked;
            bool includeSystem = _system.Checked;
            string[] directories = await Task.Run(() => BrowserFileSystem.EnumerateDirectories(path)
                .Where(directory =>
                {
                    if (BrowserFileSystem.IsServerRoot(path))
                        return includeHidden || !BrowserFileSystem.IsHiddenServerShare(path, directory);
                    FileAttributes attributes = File.GetAttributes(directory);
                    return (attributes & FileAttributes.ReparsePoint) == 0 &&
                        BrowserFileSystem.IsVisible(attributes, includeHidden, includeSystem);
                })
                .OrderBy(directory => directory, StringComparer.OrdinalIgnoreCase).ToArray(), _lifetime.Token);
            if (IsDisposed || node.TreeView != _tree) return;
            node.Nodes.Clear();
            foreach (string directory in directories)
            {
                string name = BrowserFileSystem.GetPathLeaf(directory);
                string imageKey = BrowserFileSystem.IsServerRoot(path) ? "network" : "folder";
                var child = new TreeNode(name, _icons.Images.IndexOfKey(imageKey), _icons.Images.IndexOfKey(imageKey))
                {
                    Tag = directory,
                    ToolTipText = directory
                };
                child.Nodes.Add(new TreeNode("Loading..."));
                node.Nodes.Add(child);
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or Win32Exception)
        {
            if (node.TreeView == _tree)
            {
                foreach (TreeNode loading in node.Nodes.Cast<TreeNode>().Where(child => child.Text == "Loading...").ToArray())
                    loading.Remove();
                if (!node.Nodes.Cast<TreeNode>().Any(child => child.Text == "Unavailable"))
                    node.Nodes.Add(new TreeNode("Unavailable") { ToolTipText = exception.Message, ForeColor = Color.Firebrick });
                if (BrowserFileSystem.IsServerRoot(path))
                {
                    _status.Text = $"Could not list shares on {path}. Enter a known UNC share path directly. {exception.Message}";
                    Log.Warning(exception, "Could not enumerate shares on server {ServerPath}", path);
                }
                else
                {
                    _report(exception, "Read folder tree");
                }
            }
        }
    }

    private void CollapseUnrelatedBranches(TreeNode selected)
    {
        var ancestors = new HashSet<TreeNode>();
        for (TreeNode? parent = selected.Parent; parent is not null; parent = parent.Parent) ancestors.Add(parent);
        foreach (TreeNode root in _tree.Nodes) Collapse(root);

        void Collapse(TreeNode node)
        {
            if (!ReferenceEquals(node, selected) && !ancestors.Contains(node)) node.Collapse();
            foreach (TreeNode child in node.Nodes) Collapse(child);
        }
    }

    public Task RefreshContentsAsync() => ReloadTreeAsync();

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.F5)
        {
            _ = ReloadTreeAsync();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private async Task CleanGarbageFilesAsync()
    {
        if (_cleanupRulesProvider is null || string.IsNullOrWhiteSpace(_selectedFolder))
            return;
        string folder = _selectedFolder;
        try
        {
            IReadOnlyList<KatjeCompilerFileCleanupRule> rules = await _cleanupRulesProvider(_lifetime.Token);
            FileCleanupResult result = await FileBrowserCleanupService.DeleteMatchingFilesAsync(folder, rules, _lifetime.Token);
            _status.Text = $"Removed {result.DeletedCount:N0} garbage file(s) from {folder}; {result.Failures.Count:N0} could not be deleted.";
            if (result.Failures.Count > 0)
                _report(new AggregateException("Some matching files could not be deleted.", result.Failures.Select(item => new IOException(item.Path, item.Exception))), "Clean garbage files");
            if (string.Equals(folder, _selectedFolder, StringComparison.OrdinalIgnoreCase))
                await RefreshAsync();
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or JsonException or InvalidOperationException)
        {
            _status.Text = $"Could not clean garbage files: {exception.Message}";
            _report(exception, "Clean garbage files");
        }
    }

    private async Task RefreshAsync()
    {
        if (string.IsNullOrWhiteSpace(_selectedFolder)) return;
        HideImageHoverPreview();
        int request = ++_refreshId;
        string folder = _selectedFolder;
        _status.Text = $"Loading {folder}...";
        try
        {
            BrowserFileEntry[] entries = await Task.Run(() => BrowserFileSystem.ReadEntries(folder, _hidden.Checked, _system.Checked, _lifetime.Token), _lifetime.Token);
            if (IsDisposed || request != _refreshId) return;
            BrowserFileCategory filter = SelectedCategory();
            _list.BeginUpdate();
            try
            {
                _list.Items.Clear();
                _list.Groups.Clear();
                var groups = new Dictionary<string, ListViewGroup>(StringComparer.OrdinalIgnoreCase);
                foreach (BrowserFileEntry entry in entries.Where(item => item.IsDirectory || filter == BrowserFileCategory.All || (item.Category & filter) != 0))
                {
                    string groupName = entry.IsDirectory ? "Folders" : BrowserFileSystem.CategoryName(entry.Category);
                    if (!groups.TryGetValue(groupName, out ListViewGroup? group))
                    {
                        group = new ListViewGroup(groupName, HorizontalAlignment.Left)
                        {
                            CollapsedState = ListViewGroupCollapsedState.Expanded
                        };
                        groups.Add(groupName, group);
                        _list.Groups.Add(group);
                    }
                    string size = BrowserFileSystem.FormatSize(entry.Size);
                    var item = new ListViewItem(entry.Name, EnsureIcon(entry.Path, entry.IsDirectory))
                    {
                        Tag = entry,
                        Group = group,
                        ToolTipText = BrowserFileSystem.GetCategory(entry.Path) == BrowserFileCategory.Images ? string.Empty : entry.Path
                    };
                    item.SubItems.Add(entry.Type);
                    item.SubItems.Add(size);
                    item.SubItems.Add(entry.Modified == DateTime.MinValue ? string.Empty : entry.Modified.ToString("g", CultureInfo.CurrentCulture));
                    item.SubItems.Add(entry.Created == DateTime.MinValue ? string.Empty : entry.Created.ToString("g", CultureInfo.CurrentCulture));
                    item.SubItems.Add(entry.Attributes.ToString());
                    item.SubItems.Add(entry.Path);
                    _list.Items.Add(item);
                }
            }
            finally { _list.EndUpdate(); }
            _status.Text = $"{folder} — {_list.Items.Count:N0} items";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or Win32Exception)
        {
            if (request != _refreshId || IsDisposed) return;
            if (BrowserFileSystem.IsServerRoot(folder))
            {
                _status.Text = $"Windows could not list shares on {folder}. Enter a known UNC path such as \\\\server\\share. {exception.Message}";
                Log.Warning(exception, "Could not list server shares at {ServerPath}", folder);
            }
            else
            {
                _status.Text = $"Cannot read folder: {exception.Message}";
                _report(exception, "Read folder contents");
            }
        }
    }

    private void OnFileListMouseMove(object? sender, MouseEventArgs e)
    {
        ListViewItem? item = _list.GetItemAt(e.X, e.Y);
        string? imagePath = item?.Tag is BrowserFileEntry { IsDirectory: false } entry && entry.Category == BrowserFileCategory.Images
            ? entry.Path
            : null;
        if (string.Equals(imagePath, _hoveredImagePath, StringComparison.OrdinalIgnoreCase)) return;

        HideImageHoverPreview();
        if (imagePath is null || IsDisposed) return;

        _hoveredImagePath = imagePath;
        var cancellation = new CancellationTokenSource();
        _thumbnailLoadCancellation = cancellation;
        Point popupLocation = _list.PointToScreen(new Point(e.X + 18, e.Y + 18));
        _ = ShowImageHoverPreviewAsync(imagePath, popupLocation, cancellation);
    }

    private async Task ShowImageHoverPreviewAsync(string path, Point location, CancellationTokenSource cancellation)
    {
        Bitmap? thumbnail = null;
        CancellationToken token = cancellation.Token;
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), token);
            thumbnail = await Task.Run(() => CreateThumbnail(path), token);
            if (token.IsCancellationRequested || IsDisposed || !string.Equals(path, _hoveredImagePath, StringComparison.OrdinalIgnoreCase)) return;

            Form? owner = FindForm();
            if (owner is null || owner.IsDisposed) return;

            var popup = new ImageThumbnailToolTip(thumbnail, location);
            thumbnail = null;
            _thumbnailPopup = popup;
            popup.Show(owner);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (ObjectDisposedException) when (token.IsCancellationRequested || IsDisposed || Disposing) { }
        catch (InvalidOperationException) when (token.IsCancellationRequested || IsDisposed || Disposing) { }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or ExternalException or OutOfMemoryException)
        {
            Log.Warning(exception, "Unable to create image hover thumbnail for {ImagePath}", path);
        }
        finally
        {
            thumbnail?.Dispose();
            if (ReferenceEquals(_thumbnailLoadCancellation, cancellation))
            {
                _thumbnailLoadCancellation = null;
                cancellation.Dispose();
            }
        }
    }

    private static Bitmap CreateThumbnail(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using Image source = Image.FromStream(stream, useEmbeddedColorManagement: true, validateImageData: true);
        int width = Math.Max(1, (int)Math.Round(source.Width * (400d / source.Height)));
        var thumbnail = new Bitmap(width, 400, PixelFormat.Format32bppPArgb);
        try
        {
            using Graphics graphics = Graphics.FromImage(thumbnail);
            graphics.CompositingMode = CompositingMode.SourceCopy;
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.SmoothingMode = SmoothingMode.HighQuality;
            graphics.DrawImage(source, new Rectangle(0, 0, width, 400));
            return thumbnail;
        }
        catch
        {
            thumbnail.Dispose();
            throw;
        }
    }

    private void HideImageHoverPreview()
    {
        _hoveredImagePath = null;
        _thumbnailLoadCancellation?.Cancel();
        _thumbnailLoadCancellation?.Dispose();
        _thumbnailLoadCancellation = null;
        ImageThumbnailToolTip? popup = _thumbnailPopup;
        _thumbnailPopup = null;
        if (popup is { IsDisposed: false }) popup.Close();
    }

    private void SortList(int column)
    {
        if (_sortColumn == column) _sortAscending = !_sortAscending;
        else { _sortColumn = column; _sortAscending = true; }
        _list.ListViewItemSorter = new BrowserListViewComparer(column, _sortAscending);
    }

    private string EnsureIcon(string path, bool directory)
    {
        string key = directory ? "folder" : Path.GetExtension(path).ToLowerInvariant();
        if (key.Length == 0) key = "file";
        if (!_icons.Images.ContainsKey(key))
        {
            using Icon icon = BrowserFileSystem.GetIcon(path, directory);
            _icons.Images.Add(key, icon);
        }
        return key;
    }

    private static Button CreateColumnSelector(ListView list)
    {
        var button = new Button { Text = "Columns", AutoSize = true };
        button.Click += (_, _) =>
        {
            var menu = new ContextMenuStrip();
            foreach (ColumnHeader column in list.Columns.Cast<ColumnHeader>().Skip(1))
            {
                var item = new ToolStripMenuItem(column.Text) { CheckOnClick = true, Checked = column.Width > 0 };
                item.CheckedChanged += (_, _) => column.Width = item.Checked ? Math.Max(110, column.Width) : 0;
                menu.Items.Add(item);
            }
            BrowserContextMenu.ShowTemporary(button, menu, new Point(0, button.Height));
        };
        return button;
    }

    private async void OnFileTransferCompleted(object? sender, LocalFileTransferCompletedEventArgs e)
    {
        if (string.Equals(_selectedFolder, e.Destination, StringComparison.OrdinalIgnoreCase) ||
            e.SourcePaths.Any(path => string.Equals(Path.GetDirectoryName(path), _selectedFolder, StringComparison.OrdinalIgnoreCase)))
            await RefreshAsync();
    }

    private BrowserFileCategory SelectedCategory() => _typeFilter.SelectedIndex switch
    {
        1 => BrowserFileCategory.Images,
        2 => BrowserFileCategory.Models,
        3 => BrowserFileCategory.Documents,
        4 => BrowserFileCategory.Video,
        5 => BrowserFileCategory.Audio,
        6 => BrowserFileCategory.Archives,
        7 => BrowserFileCategory.Code,
        8 => BrowserFileCategory.Other,
        _ => BrowserFileCategory.All
    };

    private void OpenSelected()
    {
        if (_list.SelectedItems.Count == 0) return;
        if (_list.SelectedItems[0].Tag is not BrowserFileEntry entry) return;
        if (entry.IsDirectory) _openFolder(entry.Path);
        else _openFile(entry.Path);
    }

    private void BeginFileDrag(ItemDragEventArgs e)
    {
        string[] paths = _list.Items.Cast<ListViewItem>().Where(item => item.Checked || item.Selected)
            .Select(item => item.Tag).OfType<BrowserFileEntry>().Where(item => !item.IsDirectory)
            .Select(item => item.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (paths.Length > 0) _list.DoDragDrop(BrowserFileSystem.CreateFileDropData(paths), DragDropEffects.Copy | DragDropEffects.Move);
    }

    private void ReceiveFiles(DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is not string[] paths || string.IsNullOrWhiteSpace(_selectedFolder)) return;
        OpenTransferPrompt(paths, _selectedFolder);
    }

    private void SetTreeDropEffect(DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(DataFormats.FileDrop) != true)
        {
            e.Effect = DragDropEffects.None;
            return;
        }
        Point location = _tree.PointToClient(new Point(e.X, e.Y));
        TreeNode? target = _tree.GetNodeAt(location);
        e.Effect = target?.Tag is string path && Directory.Exists(path)
            ? DragDropEffects.Copy | DragDropEffects.Move
            : DragDropEffects.None;
    }

    private void ReceiveFilesOnTree(DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is not string[] paths) return;
        Point location = _tree.PointToClient(new Point(e.X, e.Y));
        if (_tree.GetNodeAt(location)?.Tag is string destination && Directory.Exists(destination))
            OpenTransferPrompt(paths, destination);
    }

    private void OnListMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Right) return;
        ListViewItem? item = _list.GetItemAt(e.X, e.Y);
        if (item?.Tag is not BrowserFileEntry entry) return;
        ContextMenuStrip? custom = entry.IsDirectory ? _folderMenuFactory?.Invoke(entry.Path) : _fileMenuFactory?.Invoke(entry.Path);
        if (custom?.IsDisposed == true) custom = null;
        ContextMenuStrip menu = custom ?? new ContextMenuStrip();
        if (custom is null)
        {
            menu.Items.Add(entry.IsDirectory ? "Open folder browser" : "Open file", null, (_, _) =>
            {
                if (entry.IsDirectory) _openFolder(entry.Path);
                else _openFile(entry.Path);
            });
            if (!entry.IsDirectory) menu.Items.Add("Open containing folder", null, (_, _) => _openFolder(Path.GetDirectoryName(entry.Path)!));
        }
        if (entry.IsDirectory && _addToFavorites is not null)
            menu.Items.Add("Add folder to favorites", null, (_, _) => _addToFavorites(entry.Path));
        menu.Items.Add("Open in Explorer", null, (_, _) => OpenInExplorer(entry.Path));
        BrowserContextMenu.ShowTemporary(_list, menu, e.Location);
    }

    private void OnTreeMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Right) return;
        TreeNode? node = _tree.GetNodeAt(e.Location);
        if (node?.Tag is not string path) return;
        ContextMenuStrip? custom = _folderMenuFactory?.Invoke(path);
        if (custom?.IsDisposed == true) custom = null;
        ContextMenuStrip menu = custom ?? new ContextMenuStrip();
        if (custom is null) menu.Items.Add("Open in file browser", null, (_, _) => _openFolder(path));
        if (_addToFavorites is not null) menu.Items.Add("Add folder to favorites", null, (_, _) => _addToFavorites(path));
        menu.Items.Add("Open in Explorer", null, (_, _) => OpenInExplorer(path));
        BrowserContextMenu.ShowTemporary(_tree, menu, e.Location);
    }

    private void OpenInExplorer(string path)
    {
        try { BrowserFileSystem.OpenInExplorer(path); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or Win32Exception or InvalidOperationException)
        {
            _report(exception, "Open selected path in Windows Explorer");
        }
    }

    private void SetAllChecked(bool isChecked)
    {
        foreach (ListViewItem item in _list.Items) item.Checked = isChecked;
    }

    private void OpenTransferPrompt(IEnumerable<string> paths, string destination)
    {
        try
        {
            var prompt = new FileTransferPromptDocument(paths, destination, _report) { MdiParent = MdiParent };
            prompt.Show();
            prompt.Activate();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _report(exception, "Prepare file transfer");
        }
    }
}
