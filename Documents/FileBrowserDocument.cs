using Desktop.WinForms;

namespace KatjeCompiler.Documents;

public sealed class FileBrowserDocument : Form
{
    private static readonly MarkdownPipeline MarkdownPipeline = new MarkdownPipelineBuilder().UseAdvancedExtensions()
        .UseSoftlineBreakAsHardlineBreak().DisableHtml().Build();
    private static readonly SemaphoreSlim ThumbnailLoadConcurrency = new(4, 4);
    private readonly string _folder;
    private readonly Action<string> _openFile;
    private readonly Action<string> _openFolder;
    private readonly Action<Exception, string> _report;
    private readonly Func<string, ContextMenuStrip?>? _fileMenuFactory;
    private readonly Func<string, ContextMenuStrip?>? _folderMenuFactory;
    private readonly Action<string>? _addToFavorites;
    private readonly Func<CancellationToken, Task<IReadOnlyList<KatjeCompilerFileCleanupRule>>>? _cleanupRulesProvider;
    private readonly CheckboxOnlyListView _files = new() { Dock = DockStyle.Fill, View = View.Details, CheckBoxes = true, FullRowSelect = true, HideSelection = false, ShowItemToolTips = true };
    private readonly Panel _fileViewHost = new() { Dock = DockStyle.Fill };
    private readonly FlowLayoutPanel _thumbnailGallery = new() { Dock = DockStyle.Fill, AutoScroll = true, WrapContents = true, Padding = new Padding(6), Visible = false };
    private readonly ComboBox _viewMode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly ImageList _icons = new() { ImageSize = new Size(20, 20), ColorDepth = ColorDepth.Depth32Bit };
    private readonly Panel _previewHost = new() { Dock = DockStyle.Fill, AllowDrop = true, BackColor = SystemColors.Window };
    private readonly CheckBox _hidden = new() { Text = "Show hidden", AutoSize = true };
    private readonly CheckBox _system = new() { Text = "Show system", AutoSize = true };
    private readonly ComboBox _typeFilter = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    private readonly ToolStripStatusLabel _status = new("Ready") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly CancellationTokenSource _lifetime = new();
    private int _refreshId;
    private Control? _currentPreview;
    private Image? _previewImage;
    private BrowserFileEntry[] _visibleEntries = [];
    private BrowserThumbnailTile? _selectedThumbnail;
    private FileBrowserThumbnailService? _thumbnailService;
    private Task? _thumbnailLoadingTask;
    private int _thumbnailGeneration;
    private System.Windows.Forms.Timer? _audioTimer;
    private NAudio.Wave.AudioFileReader? _audioReader;
    private NAudio.Wave.WaveOut? _audioOutput;
    private int _sortColumn = -1;
    private bool _sortAscending = true;

    public FileBrowserDocument(string folder, Action<string> openFile, Action<string> openFolder,
        Action<Exception, string>? exceptionReporter = null,
        Func<string, ContextMenuStrip?>? fileMenuFactory = null,
        Func<string, ContextMenuStrip?>? folderMenuFactory = null,
        Action<string>? addToFavorites = null,
        Func<CancellationToken, Task<IReadOnlyList<KatjeCompilerFileCleanupRule>>>? cleanupRulesProvider = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        _folder = Path.GetFullPath(folder);
        if (!Directory.Exists(_folder)) throw new DirectoryNotFoundException($"The folder does not exist: {_folder}");
        _openFile = openFile ?? throw new ArgumentNullException(nameof(openFile));
        _openFolder = openFolder ?? throw new ArgumentNullException(nameof(openFolder));
        _report = exceptionReporter ?? ((exception, action) => Log.Error(exception, "Action {Action} failed", action));
        _fileMenuFactory = fileMenuFactory;
        _folderMenuFactory = folderMenuFactory;
        _addToFavorites = addToFavorites;
        _cleanupRulesProvider = cleanupRulesProvider;
        Text = $"File Browser — {Path.GetFileName(Path.TrimEndingDirectorySeparator(_folder))}";
        Size = new Size(1200, 800);
        MinimumSize = new Size(760, 500);
        _icons.Images.Add("folder", SystemIcons.WinLogo);
        _icons.Images.Add("file", SystemIcons.Application);
        _files.SmallImageList = _icons;
        _fileViewHost.Controls.Add(_files);
        _fileViewHost.Controls.Add(_thumbnailGallery);
        _viewMode.Items.AddRange(["List", "Thumbnails"]);
        _viewMode.SelectedIndex = 0;
        _typeFilter.Items.AddRange(["All types", "Images", "3D Models", "Documents", "Video", "Audio", "Archives", "Code", "Other"]);
        _typeFilter.SelectedIndex = 0;
        _files.Columns.Add("Name", 240);
        _files.Columns.Add("Type", 85);
        _files.Columns.Add("Size", 95, HorizontalAlignment.Right);
        _files.Columns.Add("Modified", 145);
        _files.Columns.Add("Created", 145);
        _files.Columns.Add("Attributes", 110);
        _files.Columns.Add("Path", 240);
        foreach (ColumnHeader column in _files.Columns)
            column.Width = column.Text switch { "Name" => 240, "Type" => 85, "Size" => 95, "Modified" => 145, _ => 0 };
        _files.ColumnClick += (_, e) => SortList(e.Column);

        var split = new SplitContainer { Size = new Size(1200, 700), Dock = DockStyle.Fill, Orientation = Orientation.Vertical, Panel1MinSize = 190, Panel2MinSize = 360 };
        split.Panel1.Controls.Add(_fileViewHost);
        split.Panel2.Controls.Add(_previewHost);
        var tools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(6) };
        Button cleanup = CreateButton("Clean garbage files", async (_, _) => await CleanGarbageFilesAsync());
        cleanup.Enabled = _cleanupRulesProvider is not null;
        cleanup.AccessibleDescription = "Delete files matching enabled garbage-file rules from this folder only.";
        tools.Controls.AddRange([new Label { Text = "View:", AutoSize = true, Margin = new Padding(2, 5, 2, 0) }, _viewMode,
            _hidden, _system, new Label { Text = "File type:", AutoSize = true, Margin = new Padding(10, 5, 2, 0) }, _typeFilter,
            CreateColumnSelector(_files), CreateButton("Select all", (_, _) => SetAllChecked(true)),
            CreateButton("Unselect all", (_, _) => SetAllChecked(false)), CreateButton("Refresh", async (_, _) => await RefreshAsync()),
            cleanup, CreateButton("Open", (_, _) => OpenSelection())]);
        var status = new StatusStrip();
        status.Items.Add(_status);
        var browse = new TabPage("Browse");
        browse.Controls.Add(split);
        browse.Controls.Add(tools);
        browse.Controls.Add(status);
        var about = new TabPage("About");
        about.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(18),
            Text = "This document browses one folder at a time. Check multiple files to drag them to another folder browser or AI Chat; the destination asks whether to copy or move, and existing names are never overwritten. Switch between a sortable list and thumbnails; the gallery is displayed while thumbnail images load in the background, with at most four concurrent decodes. Clean garbage files deletes enabled filename-rule matches in this folder only; manage rules in Tools > Garbage File Cleanup Settings. Select a file to preview it. Markdown and common images are rendered with native controls; audio can be played here; 3D model formats open in the OpenTK model document; types without a safe native preview show their file icon and details. Double-click a file to open its dedicated document and double-click a folder to open it in a separate file browser. Click only the checkbox to change a file's checked state; double-clicking opens the file without changing its checkbox. Use the filters to include hidden/system files or limit file types. Right-click a file or folder to open it in Windows Explorer."
        });
        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.AddRange([browse, about]);
        Controls.Add(tabs);
        _files.ItemSelectionChanged += (_, e) => { if (e.IsSelected && e.Item is ListViewItem item) Preview(item.Tag as BrowserFileEntry); };
        _files.ItemActivate += (_, _) => OpenSelection();
        _files.ItemDrag += (_, e) => BeginFileDrag(e);
        _files.MouseUp += OnFileMouseUp;
        _files.AllowDrop = true;
        _thumbnailGallery.AllowDrop = true;
        _viewMode.SelectedIndexChanged += async (_, _) => await ChangeViewModeAsync();
        _files.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy | DragDropEffects.Move : DragDropEffects.None;
        _files.DragDrop += (_, e) => ReceiveFiles(e);
        _previewHost.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy | DragDropEffects.Move : DragDropEffects.None;
        _previewHost.DragDrop += (_, e) => ReceiveFiles(e);
        _thumbnailGallery.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy | DragDropEffects.Move : DragDropEffects.None;
        _thumbnailGallery.DragDrop += (_, e) => ReceiveFiles(e);
        _hidden.CheckedChanged += async (_, _) => await RefreshAsync();
        _system.CheckedChanged += async (_, _) => await RefreshAsync();
        _typeFilter.SelectedIndexChanged += async (_, _) => await RefreshAsync();
        Shown += async (_, _) => { SetInitialSplitter(split); await RefreshAsync(); };
        split.SizeChanged += (_, _) => SetSplitter(split, 0.30);
        FileTransferNotifications.Completed += OnFileTransferCompleted;
        FormClosing += (_, _) => { _lifetime.Cancel(); _thumbnailService?.Cancel(); };
        FormClosed += async (_, _) =>
        {
            FileTransferNotifications.Completed -= OnFileTransferCompleted;
            await DisposeResourcesAsync();
        };
    }

    public string FolderPath => _folder;

    private static Button CreateButton(string label, EventHandler handler)
    {
        var button = new Button { Text = label, AutoSize = true };
        button.Click += handler;
        return button;
    }

    private static void SetInitialSplitter(SplitContainer split) => SetSplitter(split, 0.30);

    private static void SetSplitter(SplitContainer split, double ratio)
    {
        if (split.IsDisposed || split.Width <= split.Panel1MinSize + split.Panel2MinSize + split.SplitterWidth) return;
        split.SplitterDistance = Math.Clamp((int)Math.Round(split.ClientSize.Width * ratio), split.Panel1MinSize,
            split.ClientSize.Width - split.Panel2MinSize - split.SplitterWidth);
    }

    public Task RefreshContentsAsync() => RefreshAsync();

    private async Task RefreshAsync()
    {
        int request = ++_refreshId;
        _status.Text = $"Loading {_folder}...";
        try
        {
            BrowserFileEntry[] entries = await Task.Run(() => BrowserFileSystem.ReadEntries(_folder, _hidden.Checked, _system.Checked, _lifetime.Token), _lifetime.Token);
            if (IsDisposed || request != _refreshId) return;
            BrowserFileCategory filter = SelectedCategory();
            _visibleEntries = entries.Where(item => item.IsDirectory || filter == BrowserFileCategory.All || (item.Category & filter) != 0).ToArray();
            _files.BeginUpdate();
            try
            {
                _files.Items.Clear();
                _files.Groups.Clear();
                var groups = new Dictionary<string, ListViewGroup>(StringComparer.OrdinalIgnoreCase);
                foreach (BrowserFileEntry entry in _visibleEntries)
                {
                    string groupName = entry.IsDirectory ? "Folders" : BrowserFileSystem.CategoryName(entry.Category);
                    if (!groups.TryGetValue(groupName, out ListViewGroup? group))
                    {
                        group = new ListViewGroup(groupName, HorizontalAlignment.Left)
                        {
                            CollapsedState = ListViewGroupCollapsedState.Expanded
                        };
                        groups.Add(groupName, group);
                        _files.Groups.Add(group);
                    }
                    var item = new ListViewItem(entry.Name, EnsureIcon(entry.Path, entry.IsDirectory))
                    {
                        Tag = entry,
                        Group = group,
                        ToolTipText = entry.Path
                    };
                    item.SubItems.Add(entry.Type);
                    item.SubItems.Add(BrowserFileSystem.FormatSize(entry.Size));
                    item.SubItems.Add(entry.Modified == DateTime.MinValue ? string.Empty : entry.Modified.ToString("g", CultureInfo.CurrentCulture));
                    item.SubItems.Add(entry.Created == DateTime.MinValue ? string.Empty : entry.Created.ToString("g", CultureInfo.CurrentCulture));
                    item.SubItems.Add(entry.Attributes.ToString());
                    item.SubItems.Add(entry.Path);
                    _files.Items.Add(item);
                }
            }
            finally { _files.EndUpdate(); }
            _status.Text = $"{_folder} — {_files.Items.Count:N0} items";
            if (_files.Items.Count > 0 && _files.Items[0] is { } firstItem) firstItem.Selected = true;
            else Preview(null);
            if (_viewMode.SelectedIndex == 1) await PopulateThumbnailGalleryAsync(_visibleEntries);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or Win32Exception)
        {
            if (request != _refreshId || IsDisposed) return;
            _status.Text = $"Cannot read folder: {exception.Message}";
            _report(exception, "Read file browser folder");
        }
    }

    private async Task ChangeViewModeAsync()
    {
        bool thumbnails = _viewMode.SelectedIndex == 1;
        _files.Visible = !thumbnails;
        _thumbnailGallery.Visible = thumbnails;
        if (thumbnails)
        {
            await PopulateThumbnailGalleryAsync(_visibleEntries);
        }
        else
        {
            _thumbnailGeneration++;
            foreach (ListViewItem item in _files.Items)
            {
                if (item.Tag is BrowserFileEntry entry && _thumbnailGallery.Controls.OfType<BrowserThumbnailTile>()
                    .FirstOrDefault(tile => string.Equals(tile.Entry.Path, entry.Path, StringComparison.OrdinalIgnoreCase)) is { } tile)
                    item.Checked = tile.IsChecked;
            }
            await StopThumbnailLoadingAsync();
        }
    }

    private async Task PopulateThumbnailGalleryAsync(BrowserFileEntry[] entries)
    {
        int generation = ++_thumbnailGeneration;
        await StopThumbnailLoadingAsync();
        if (generation != _thumbnailGeneration || _lifetime.IsCancellationRequested || IsDisposed || _viewMode.SelectedIndex != 1) return;
        _selectedThumbnail = null;
        _thumbnailGallery.SuspendLayout();
        try
        {
            foreach (Control control in _thumbnailGallery.Controls.Cast<Control>().ToArray()) control.Dispose();
            _thumbnailGallery.Controls.Clear();
            HashSet<string> checkedPaths = _files.Items.Cast<ListViewItem>()
                .Where(item => item.Checked && item.Tag is BrowserFileEntry)
                .Select(item => ((BrowserFileEntry)item.Tag!).Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < entries.Length; index++)
            {
                if (generation != _thumbnailGeneration || _lifetime.IsCancellationRequested || IsDisposed || _viewMode.SelectedIndex != 1) return;
                BrowserFileEntry entry = entries[index];
                var tile = new BrowserThumbnailTile(entry) { AccessibleDescription = entry.Path, IsChecked = checkedPaths.Contains(entry.Path) };
                tile.AllowDrop = true;
                tile.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy | DragDropEffects.Move : DragDropEffects.None;
                tile.DragDrop += (_, e) => ReceiveFiles(e);
                tile.Selected += (_, _) => SelectThumbnail(tile);
                tile.Activated += (_, _) => OpenThumbnail(tile.Entry);
                tile.ContextRequested += (_, _) => ShowEntryContextMenu(tile.Entry, tile, tile.PointToClient(Cursor.Position));
                tile.DragRequested += (_, _) => BeginThumbnailDrag(tile);
                _thumbnailGallery.Controls.Add(tile);
                if (entry.Category != BrowserFileCategory.Images)
                {
                    using Icon icon = BrowserFileSystem.GetIcon(entry.Path, entry.IsDirectory);
                    tile.SetIcon(icon.ToBitmap());
                }
                if (index % 64 == 63)
                    await Task.Yield();
            }
        }
        finally { _thumbnailGallery.ResumeLayout(performLayout: true); }

        BrowserThumbnailTile[] imageTiles = _thumbnailGallery.Controls.OfType<BrowserThumbnailTile>()
            .Where(tile => tile.Entry.Category == BrowserFileCategory.Images).ToArray();
        if (imageTiles.Length == 0) return;

        var service = new FileBrowserThumbnailService(_lifetime.Token);
        _thumbnailService = service;
        _thumbnailLoadingTask = LoadThumbnailResultsAsync(service, imageTiles);
    }

    private async Task LoadThumbnailResultsAsync(FileBrowserThumbnailService service, BrowserThumbnailTile[] imageTiles)
    {
        Task processing = service.ProcessAsync(imageTiles);
        try
        {
            await foreach (FileBrowserThumbnailResult result in service.Results.ReadAllAsync(service.CancellationToken).ConfigureAwait(true))
            {
                BrowserThumbnailTile tile = result.Placeholder;
                if (IsDisposed || tile.IsDisposed || !_thumbnailGallery.Controls.Contains(tile))
                {
                    result.Image?.Dispose();
                    continue;
                }
                if (result.Error is not null)
                {
                    tile.SetThumbnailError(result.Error.Message);
                    Log.Warning(result.Error, "Unable to create file-browser thumbnail for {ImagePath}", tile.Entry.Path);
                }
                else if (result.Image is { } thumbnail)
                {
                    tile.SetThumbnail(thumbnail);
                }
            }
            await processing;
        }
        catch (OperationCanceledException) when (service.CancellationToken.IsCancellationRequested)
        {
            await processing;
        }
        catch (Exception exception)
        {
            _report(exception, "Load file-browser thumbnails");
        }
        finally
        {
            if (ReferenceEquals(_thumbnailService, service)) _thumbnailService = null;
            try { await service.DisposeAsync(); }
            catch (Exception exception) { _report(exception, "Dispose file-browser thumbnail loader"); }
        }
    }

    private async Task StopThumbnailLoadingAsync()
    {
        FileBrowserThumbnailService? service = _thumbnailService;
        Task? loadingTask = _thumbnailLoadingTask;
        _thumbnailService = null;
        _thumbnailLoadingTask = null;
        if (service is null)
        {
            if (loadingTask is not null)
                await loadingTask;
            return;
        }
        service.Cancel();
        if (loadingTask is not null)
            await loadingTask;
        else
            await service.DisposeAsync();
    }

    private async Task CleanGarbageFilesAsync()
    {
        if (_cleanupRulesProvider is null)
            return;
        try
        {
            IReadOnlyList<KatjeCompilerFileCleanupRule> rules = await _cleanupRulesProvider(_lifetime.Token);
            FileCleanupResult result = await FileBrowserCleanupService.DeleteMatchingFilesAsync(_folder, rules, _lifetime.Token);
            _status.Text = $"Removed {result.DeletedCount:N0} garbage file(s) from {_folder}; {result.Failures.Count:N0} could not be deleted.";
            if (result.Failures.Count > 0)
                _report(new AggregateException("Some matching files could not be deleted.", result.Failures.Select(item => new IOException(item.Path, item.Exception))), "Clean garbage files");
            await RefreshAsync();
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or JsonException or InvalidOperationException)
        {
            _report(exception, "Clean garbage files");
            _status.Text = $"Could not clean garbage files: {exception.Message}";
        }
    }

    private void SelectThumbnail(BrowserThumbnailTile selected)
    {
        foreach (BrowserThumbnailTile tile in _thumbnailGallery.Controls.OfType<BrowserThumbnailTile>())
            tile.SetSelected(ReferenceEquals(tile, selected));
        _selectedThumbnail = selected;
        Preview(selected.Entry);
    }

    private void OpenThumbnail(BrowserFileEntry entry)
    {
        if (entry.IsDirectory) _openFolder(entry.Path);
        else _openFile(entry.Path);
    }

    private void BeginThumbnailDrag(BrowserThumbnailTile source)
    {
        string[] paths = GetThumbnailDragPaths(source);
        if (paths.Length > 0) _thumbnailGallery.DoDragDrop(BrowserFileSystem.CreateFileDropData(paths), DragDropEffects.Copy | DragDropEffects.Move);
    }

    private string[] GetThumbnailDragPaths(BrowserThumbnailTile source) => _thumbnailGallery.Controls.OfType<BrowserThumbnailTile>()
        .Where(tile => tile.IsChecked || ReferenceEquals(tile, source) || ReferenceEquals(tile, _selectedThumbnail))
        .Select(tile => tile.Entry).Where(entry => !entry.IsDirectory).Select(entry => entry.Path)
        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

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

    private void Preview(BrowserFileEntry? entry)
    {
        StopAudio();
        foreach (Control control in _previewHost.Controls.Cast<Control>().ToArray())
        {
            _previewHost.Controls.Remove(control);
            control.Dispose();
        }
        _previewImage?.Dispose();
        _previewImage = null;
        _currentPreview = null;
        if (entry is null)
        {
            ShowPlaceholder("Select a file to preview");
            return;
        }
        if (entry.IsDirectory)
        {
            ShowPlaceholder($"📁  {entry.Name}{Environment.NewLine}{entry.Path}");
            return;
        }

        try
        {
            string extension = Path.GetExtension(entry.Path);
            if (extension.Equals(".md", StringComparison.OrdinalIgnoreCase) || extension.Equals(".markdown", StringComparison.OrdinalIgnoreCase))
                ShowMarkdownPreview(entry);
            else if (IsImage(extension))
                ShowImagePreview(entry);
            else if (BrowserFileSystem.GetCategory(entry.Path) == BrowserFileCategory.Audio)
                ShowAudioPreview(entry);
            else if (BrowserFileSystem.GetCategory(entry.Path) == BrowserFileCategory.Video)
                ShowVideoPreview(entry);
            else
                ShowIconPreview(entry);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or NotSupportedException or COMException)
        {
            ShowPlaceholder($"Preview unavailable: {exception.Message}");
            _report(exception, "Preview file");
        }
    }

    private void ShowPlaceholder(string text)
    {
        var placeholder = new Label { Dock = DockStyle.Fill, Text = text, TextAlign = ContentAlignment.MiddleCenter, Padding = new Padding(24) };
        _previewHost.Controls.Add(placeholder);
        _currentPreview = placeholder;
        EnablePreviewDrop(placeholder);
    }

    private void ShowIconPreview(BrowserFileEntry entry)
    {
        using Icon icon = BrowserFileSystem.GetIcon(entry.Path, directory: false);
        _previewImage = icon.ToBitmap();
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(24) };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 70));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 30));
        layout.Controls.Add(new PictureBox { Dock = DockStyle.Fill, Image = _previewImage, SizeMode = PictureBoxSizeMode.CenterImage }, 0, 0);
        layout.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Text = $"{entry.Name}{Environment.NewLine}{BrowserFileSystem.FormatSize(entry.Size)} — {entry.Modified:g}{Environment.NewLine}{entry.Path}",
            TextAlign = ContentAlignment.TopCenter,
            AutoEllipsis = true
        }, 0, 1);
        _previewHost.Controls.Add(layout);
        _currentPreview = layout;
        EnablePreviewDrop(layout);
        _status.Text = $"No native preview is available — {entry.Name}";
    }

    private void ShowImagePreview(BrowserFileEntry entry)
    {
        using var stream = new FileStream(entry.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using Image source = Image.FromStream(stream, useEmbeddedColorManagement: true, validateImageData: true);
        _previewImage = new Bitmap(source);
        var canvas = new ImagePreviewCanvas(_previewImage) { Dock = DockStyle.Fill };
        _previewHost.Controls.Add(canvas);
        _currentPreview = canvas;
        EnablePreviewDrop(canvas);
        _status.Text = $"{entry.Name} — {_previewImage.Width:N0} × {_previewImage.Height:N0} px; wheel zooms, drag pans";
    }

    private void ShowMarkdownPreview(BrowserFileEntry entry)
    {
        string source = File.ReadAllText(entry.Path);
        string html = Markdown.ToHtml(source, MarkdownPipeline);
        var content = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = false,
            DetectUrls = true,
            WordWrap = true,
            BorderStyle = BorderStyle.None,
            BackColor = Color.White,
            ForeColor = Color.FromArgb(32, 33, 36),
            Font = new Font("Segoe UI", 10F)
        };
        content.Rtf = MarkdownToRtf(html);
        content.ReadOnly = true;
        _previewHost.Controls.Add(content);
        _currentPreview = content;
        EnablePreviewDrop(content);
        _status.Text = $"Formatted Markdown preview — {entry.Name}";
    }

    private void ShowAudioPreview(BrowserFileEntry entry)
    {
        _audioReader = new NAudio.Wave.AudioFileReader(entry.Path);
        _audioOutput = new NAudio.Wave.WaveOut();
        _audioOutput.Init(_audioReader);
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24), ColumnCount = 1, RowCount = 4 };
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        panel.Controls.Add(new Label { Text = $"♫  {entry.Name}", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 16, FontStyle.Bold) }, 0, 0);
        var controls = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Anchor = AnchorStyles.None };
        controls.Controls.Add(CreateButton("Play", (_, _) => _audioOutput?.Play()));
        controls.Controls.Add(CreateButton("Pause", (_, _) => _audioOutput?.Pause()));
        controls.Controls.Add(CreateButton("Stop", (_, _) => { _audioOutput?.Stop(); if (_audioReader is not null) _audioReader.Position = 0; }));
        panel.Controls.Add(controls, 0, 1);
        var timeline = new TrackBar { Dock = DockStyle.Fill, Minimum = 0, Maximum = Math.Max(1, (int)_audioReader.TotalTime.TotalSeconds), TickFrequency = 10 };
        timeline.Scroll += (_, _) => { if (_audioReader is not null) _audioReader.CurrentTime = TimeSpan.FromSeconds(timeline.Value); };
        panel.Controls.Add(timeline, 0, 2);
        _audioTimer = new System.Windows.Forms.Timer { Interval = 500 };
        _audioTimer.Tick += (_, _) => { if (_audioReader is not null && !timeline.Focused) timeline.Value = Math.Clamp((int)_audioReader.CurrentTime.TotalSeconds, timeline.Minimum, timeline.Maximum); };
        _audioTimer.Start();
        _previewHost.Controls.Add(panel);
        _currentPreview = panel;
        EnablePreviewDrop(panel);
        _status.Text = $"Audio preview — {entry.Name}; playback starts only when Play is selected";
    }

    private void EnablePreviewDrop(Control control)
    {
        control.AllowDrop = true;
        control.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy | DragDropEffects.Move : DragDropEffects.None;
        control.DragDrop += (_, e) => ReceiveFiles(e);
        foreach (Control child in control.Controls) EnablePreviewDrop(child);
    }

    private void ShowVideoPreview(BrowserFileEntry entry)
    {
        var player = new WindowsMediaPreviewControl { Dock = DockStyle.Fill, BackColor = Color.Black };
        _previewHost.Controls.Add(player);
        _currentPreview = player;
        dynamic mediaPlayer = player.GetPlayer();
        mediaPlayer.uiMode = "full";
        mediaPlayer.stretchToFit = true;
        mediaPlayer.enableContextMenu = false;
        mediaPlayer.settings.autoStart = false;
        mediaPlayer.URL = entry.Path;
        EnablePreviewDrop(player);
        _status.Text = $"Video preview — {entry.Name}; select Play in the native media controls";
    }

    private static bool IsImage(string extension) => extension.ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".tif" or ".tiff" or ".ico";

    private void SortList(int column)
    {
        if (_sortColumn == column) _sortAscending = !_sortAscending;
        else { _sortColumn = column; _sortAscending = true; }
        _files.ListViewItemSorter = new BrowserListViewComparer(column, _sortAscending);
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
        if (string.Equals(_folder, e.Destination, StringComparison.OrdinalIgnoreCase) ||
            e.SourcePaths.Any(path => string.Equals(Path.GetDirectoryName(path), _folder, StringComparison.OrdinalIgnoreCase)))
            await RefreshAsync();
    }

    private void OpenSelection()
    {
        if (_viewMode.SelectedIndex == 1)
        {
            if (_selectedThumbnail is not null) OpenThumbnail(_selectedThumbnail.Entry);
            return;
        }
        if (_files.SelectedItems.Count == 0 || _files.SelectedItems[0].Tag is not BrowserFileEntry entry) return;
        if (entry.IsDirectory) _openFolder(entry.Path);
        else _openFile(entry.Path);
    }

    private void BeginFileDrag(ItemDragEventArgs e)
    {
        string[] paths = _files.Items.Cast<ListViewItem>()
            .Where(item => item.Checked || item.Selected)
            .Select(item => item.Tag).OfType<BrowserFileEntry>()
            .Where(item => !item.IsDirectory).Select(item => item.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (paths.Length > 0) _files.DoDragDrop(BrowserFileSystem.CreateFileDropData(paths), DragDropEffects.Copy | DragDropEffects.Move);
    }

    private void ReceiveFiles(DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is not string[] paths) return;
        try
        {
            var prompt = new FileTransferPromptDocument(paths, _folder, _report) { MdiParent = MdiParent };
            prompt.Show();
            prompt.Activate();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _report(exception, "Prepare file transfer");
        }
    }

    private void OnFileMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Right) return;
        ListViewItem? item = _files.GetItemAt(e.X, e.Y);
        if (item?.Tag is BrowserFileEntry entry) ShowEntryContextMenu(entry, _files, e.Location);
    }

    private void ShowEntryContextMenu(BrowserFileEntry entry, Control owner, Point location)
    {
        ContextMenuStrip? custom = entry.IsDirectory ? _folderMenuFactory?.Invoke(entry.Path) : _fileMenuFactory?.Invoke(entry.Path);
        if (custom?.IsDisposed == true) custom = null;
        ContextMenuStrip menu = custom ?? new ContextMenuStrip();
        if (custom is null)
        {
            menu.Items.Add(entry.IsDirectory ? "Open folder" : "Open file", null, (_, _) =>
            {
                if (entry.IsDirectory) _openFolder(entry.Path);
                else _openFile(entry.Path);
            });
        }
        if (entry.IsDirectory && _addToFavorites is not null)
            menu.Items.Add("Add folder to favorites", null, (_, _) => _addToFavorites(entry.Path));
        menu.Items.Add("Open in Explorer", null, (_, _) => OpenInExplorer(entry.Path));
        BrowserContextMenu.ShowTemporary(owner, menu, location);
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
        foreach (ListViewItem item in _files.Items) item.Checked = isChecked;
        foreach (BrowserThumbnailTile tile in _thumbnailGallery.Controls.OfType<BrowserThumbnailTile>()) tile.IsChecked = isChecked;
    }

    private void StopAudio()
    {
        _audioTimer?.Stop();
        _audioTimer?.Dispose();
        _audioTimer = null;
        _audioOutput?.Stop();
        _audioOutput?.Dispose();
        _audioOutput = null;
        _audioReader?.Dispose();
        _audioReader = null;
    }

    private async Task DisposeResourcesAsync()
    {
        _lifetime.Cancel();
        await StopThumbnailLoadingAsync();
        _lifetime.Dispose();
        StopAudio();
        _previewImage?.Dispose();
        _previewImage = null;
        _icons.Dispose();
    }

    private static string MarkdownToRtf(string html)
    {
        XDocument document = XDocument.Parse($"<root>{html}</root>", LoadOptions.PreserveWhitespace);
        var rtf = new StringBuilder(@"{\rtf1\ansi\deff0{\fonttbl{\f0 Segoe UI;}{\f1 Consolas;}}{\colortbl;\red32\green33\blue36;\red240\green242\blue245;}");
        foreach (XNode node in document.Root!.Nodes()) AppendMarkdownNode(rtf, node);
        rtf.Append('}');
        return rtf.ToString();
    }

    private static void AppendMarkdownNode(StringBuilder rtf, XNode node)
    {
        if (node is XText text)
        {
            if (!string.IsNullOrWhiteSpace(text.Value)) AppendRtfText(rtf, text.Value);
            return;
        }
        if (node is not XElement element) return;
        string tag = element.Name.LocalName;
        if (tag.Length == 2 && tag[0] == 'h' && char.IsDigit(tag[1]))
        {
            int level = tag[1] - '0';
            rtf.Append($@"\par\sb180\sa100\b\fs{Math.Max(24, 40 - level * 3)} ");
            AppendMarkdownChildren(rtf, element);
            rtf.Append(@"\b0\fs20\sb0\sa0\par ");
            return;
        }
        switch (tag)
        {
            case "p": rtf.Append(@"\par "); AppendMarkdownChildren(rtf, element); rtf.Append(@"\par "); break;
            case "strong": case "b": rtf.Append(@"{\b "); AppendMarkdownChildren(rtf, element); rtf.Append('}'); break;
            case "em": case "i": rtf.Append(@"{\i "); AppendMarkdownChildren(rtf, element); rtf.Append('}'); break;
            case "del": case "s": rtf.Append(@"{\strike "); AppendMarkdownChildren(rtf, element); rtf.Append('}'); break;
            case "code": rtf.Append(@"{\f1\fs18\highlight2 "); AppendMarkdownChildren(rtf, element); rtf.Append('}'); break;
            case "pre": rtf.Append(@"\par\li240{\f1\fs18\highlight2 "); AppendMarkdownChildren(rtf, element); rtf.Append(@"}\li0\par "); break;
            case "blockquote": rtf.Append(@"\par\li360 "); AppendMarkdownChildren(rtf, element); rtf.Append(@"\li0\par "); break;
            case "ul": case "ol":
                int number = 1;
                foreach (XElement item in element.Elements("li"))
                {
                    rtf.Append(@"\par\li360\fi-240 ");
                    if (tag == "ol") rtf.Append(number++).Append(". ");
                    else rtf.Append(@"\bullet\tab ");
                    AppendMarkdownChildren(rtf, item);
                    rtf.Append(@"\li0\fi0 ");
                }
                rtf.Append(@"\par ");
                break;
            case "br": rtf.Append(@"\line "); break;
            case "hr": rtf.Append(@"\par\brdrb\brdrs\brdrw10\brsp20\par "); break;
            case "tr":
                rtf.Append(@"\par ");
                foreach (XElement cell in element.Elements())
                {
                    AppendMarkdownChildren(rtf, cell);
                    rtf.Append(@"\tab ");
                }
                rtf.Append(@"\par ");
                break;
            default: AppendMarkdownChildren(rtf, element); break;
        }
    }

    private static void AppendMarkdownChildren(StringBuilder rtf, XElement element)
    {
        foreach (XNode child in element.Nodes()) AppendMarkdownNode(rtf, child);
    }

    private static void AppendRtfText(StringBuilder rtf, string value)
    {
        foreach (char character in value)
            switch (character)
            {
                case '\\': rtf.Append(@"\\"); break;
                case '{': rtf.Append(@"\{"); break;
                case '}': rtf.Append(@"\}"); break;
                case '\r': break;
                case '\n': rtf.Append(@"\line "); break;
                case '\t': rtf.Append(@"\tab "); break;
                default:
                    if (character < 0x20) continue;
                    if (character > 0x7e) rtf.Append(@"\u").Append(unchecked((short)character)).Append('?');
                    else rtf.Append(character);
                    break;
            }
    }

    private sealed class WindowsMediaPreviewControl : AxHost
    {
        public WindowsMediaPreviewControl() : base("6BF52A52-394A-11D3-B153-00C04F79FAA6") { }
        public object GetPlayer() => GetOcx() ?? throw new InvalidOperationException("Windows Media Player could not initialize its native control.");
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.F5)
        {
            _ = RefreshAsync();
            return true;
        }
        Keys key = keyData & Keys.KeyCode;
        if ((keyData & Keys.Modifiers) == Keys.None && key is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown)
        {
            if (_viewMode.SelectedIndex == 1) NavigateThumbnailSelection(key);
            else NavigateListSelection(key);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void NavigateListSelection(Keys key)
    {
        if (_files.Items.Count == 0) return;
        int current = _files.SelectedIndices.Count > 0 ? _files.SelectedIndices[0] : 0;
        int step = key is Keys.Up or Keys.Left or Keys.PageUp ? -1 : 1;
        int target = key switch
        {
            Keys.Home => 0,
            Keys.End => _files.Items.Count - 1,
            Keys.PageUp => Math.Max(0, current - Math.Max(1, _files.ClientSize.Height / Math.Max(1, _files.Font.Height))),
            Keys.PageDown => Math.Min(_files.Items.Count - 1, current + Math.Max(1, _files.ClientSize.Height / Math.Max(1, _files.Font.Height))),
            _ => Math.Clamp(current + step, 0, _files.Items.Count - 1)
        };
        foreach (ListViewItem selected in _files.SelectedItems.Cast<ListViewItem>().ToArray()) selected.Selected = false;
        _files.Items[target].Selected = true;
        _files.Items[target].Focused = true;
        _files.Items[target].EnsureVisible();
        _files.Focus();
    }

    private void NavigateThumbnailSelection(Keys key)
    {
        BrowserThumbnailTile[] tiles = _thumbnailGallery.Controls.OfType<BrowserThumbnailTile>().ToArray();
        if (tiles.Length == 0) return;
        int current = Array.IndexOf(tiles, _selectedThumbnail);
        int step = key is Keys.Up or Keys.Left or Keys.PageUp ? -1 : 1;
        int target = key switch
        {
            Keys.Home => 0,
            Keys.End => tiles.Length - 1,
            _ => Math.Clamp((current < 0 ? 0 : current) + step, 0, tiles.Length - 1)
        };
        SelectThumbnail(tiles[target]);
        _thumbnailGallery.ScrollControlIntoView(tiles[target]);
    }

    private sealed class ImagePreviewCanvas : Control
    {
        private readonly Image _image;
        private float _zoom = 1f;
        private Point _dragOrigin;
        private bool _dragging;

        public ImagePreviewCanvas(Image image)
        {
            _image = image;
            DoubleBuffered = true;
            BackColor = Color.FromArgb(36, 36, 36);
            TabStop = true;
            MouseWheel += (_, e) =>
            {
                _zoom = Math.Clamp(_zoom * (e.Delta > 0 ? 1.15f : 1f / 1.15f), 0.05f, 20f);
                Invalidate();
            };
            MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) { _dragging = true; _dragOrigin = e.Location; Cursor = Cursors.Hand; } };
            MouseMove += (_, e) => { if (_dragging) { _offset.X += e.X - _dragOrigin.X; _offset.Y += e.Y - _dragOrigin.Y; _dragOrigin = e.Location; Invalidate(); } };
            MouseEnter += (_, _) => Focus();
            MouseUp += (_, _) => { _dragging = false; Cursor = Cursors.Default; };
            DoubleClick += (_, _) => { _zoom = 1f; _offset = Point.Empty; Invalidate(); };
        }

        private Point _offset;

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float fit = Math.Min((float)ClientSize.Width / _image.Width, (float)ClientSize.Height / _image.Height);
            float scale = Math.Max(0.01f, Math.Min(1f, fit)) * _zoom;
            int width = Math.Max(1, (int)(_image.Width * scale));
            int height = Math.Max(1, (int)(_image.Height * scale));
            var bounds = new Rectangle((ClientSize.Width - width) / 2 + _offset.X, (ClientSize.Height - height) / 2 + _offset.Y, width, height);
            e.Graphics.DrawImage(_image, bounds);
        }
    }
}
