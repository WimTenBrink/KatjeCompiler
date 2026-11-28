using KatjeCompiler.UI;

namespace KatjeCompiler.Documents;

[Flags]
public enum BrowserFileCategory
{
    None = 0,
    Images = 1,
    Documents = 2,
    Video = 4,
    Audio = 8,
    Archives = 16,
    Code = 32,
    Other = 64,
    Models = 128,
    All = Images | Documents | Video | Audio | Archives | Code | Other | Models
}

public sealed record BrowserFileEntry(string Name, string Path, bool IsDirectory, string Type, long? Size,
    DateTime Modified, DateTime Created, FileAttributes Attributes)
{
    public BrowserFileCategory Category => IsDirectory ? BrowserFileCategory.None : BrowserFileSystem.GetCategory(Path);
}

internal static class BrowserFileSystem
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".tif", ".tiff", ".webp", ".ico" };
    private static readonly HashSet<string> DocumentExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".txt", ".md", ".markdown", ".pdf", ".rtf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".csv", ".json", ".xml" };
    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".mp4", ".avi", ".mkv", ".mov", ".wmv", ".webm", ".m4v" };
    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".mp3", ".wav", ".ogg", ".m4a", ".aac", ".flac" };
    private static readonly HashSet<string> ArchiveExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".zip", ".7z", ".rar", ".tar", ".gz", ".bz2" };
    private static readonly HashSet<string> CodeExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".cs", ".js", ".ts", ".py", ".java", ".go", ".rs", ".cpp", ".h", ".ps1", ".sh", ".css", ".html", ".htm", ".sql", ".ini", ".yaml", ".yml", ".toml",
            ".scm", ".st", ".ob", ".m3", ".sim", ".adb", ".e", ".ml", ".hs", ".erl", ".ex", ".d", ".nim", ".cr", ".rb", ".ijs", ".apl", ".k", ".pl", ".gs", ".bf", ".brainfuck" };
    private static readonly HashSet<string> ModelExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".3ds", ".3mf", ".ac", ".ase", ".b3d", ".blend", ".cob", ".dae", ".dxf", ".fbx", ".glb", ".gltf", ".ifc", ".irrmesh", ".lwo", ".lws", ".md2", ".md3", ".md5mesh", ".ms3d", ".obj", ".off", ".ply", ".stl", ".wrl", ".x", ".x3d" };

    public static BrowserFileCategory GetCategory(string path)
    {
        string extension = System.IO.Path.GetExtension(path);
        if (ImageExtensions.Contains(extension)) return BrowserFileCategory.Images;
        if (ModelExtensions.Contains(extension)) return BrowserFileCategory.Models;
        if (DocumentExtensions.Contains(extension)) return BrowserFileCategory.Documents;
        if (VideoExtensions.Contains(extension)) return BrowserFileCategory.Video;
        if (AudioExtensions.Contains(extension)) return BrowserFileCategory.Audio;
        if (ArchiveExtensions.Contains(extension)) return BrowserFileCategory.Archives;
        if (CodeExtensions.Contains(extension)) return BrowserFileCategory.Code;
        return BrowserFileCategory.Other;
    }

    public static string CategoryName(BrowserFileCategory category) => category switch
    {
        BrowserFileCategory.Images => "Images",
        BrowserFileCategory.Models => "3D Models",
        BrowserFileCategory.Documents => "Documents",
        BrowserFileCategory.Video => "Video",
        BrowserFileCategory.Audio => "Audio",
        BrowserFileCategory.Archives => "Archives",
        BrowserFileCategory.Code => "Code",
        _ => "Other"
    };

    public static BrowserFileEntry[] ReadEntries(string folder, bool includeHidden, bool includeSystem, CancellationToken cancellationToken)
    {
        var entries = new List<BrowserFileEntry>();
        bool isServerRoot = IsServerRoot(folder);
        foreach (string directory in EnumerateDirectories(folder))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (isServerRoot)
            {
                if (!includeHidden && IsHiddenServerShare(folder, directory)) continue;
                entries.Add(new BrowserFileEntry(GetPathLeaf(directory), directory, true, "Network share", null,
                    DateTime.MinValue, DateTime.MinValue, FileAttributes.Directory));
                continue;
            }

            FileAttributes attributes = File.GetAttributes(directory);
            if ((attributes & FileAttributes.ReparsePoint) != 0 || !IsVisible(attributes, includeHidden, includeSystem)) continue;
            var info = new DirectoryInfo(directory);
            entries.Add(new BrowserFileEntry(info.Name, directory, true, "Folder", null, info.LastWriteTime, info.CreationTime, attributes));
        }
        if (!isServerRoot)
        {
            foreach (string file in Directory.EnumerateFiles(folder))
            {
                cancellationToken.ThrowIfCancellationRequested();
                FileAttributes attributes = File.GetAttributes(file);
                if (!IsVisible(attributes, includeHidden, includeSystem)) continue;
                var info = new FileInfo(file);
                entries.Add(new BrowserFileEntry(info.Name, file, false, info.Extension, info.Length, info.LastWriteTime, info.CreationTime, attributes));
            }
        }
        return entries.OrderBy(item => item.IsDirectory ? 0 : 1).ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static bool IsVisible(FileAttributes attributes, bool includeHidden, bool includeSystem) =>
        (includeHidden || (attributes & FileAttributes.Hidden) == 0) &&
        (includeSystem || (attributes & FileAttributes.System) == 0);

    public static string[] EnumerateDirectories(string path)
    {
        if (!IsServerRoot(path)) return Directory.EnumerateDirectories(path).ToArray();
        var shares = new List<string>();
        uint resumeHandle = 0;
        int result;
        do
        {
            IntPtr buffer = IntPtr.Zero;
            result = NetShareEnum(path, 1, out buffer, uint.MaxValue, out uint entriesRead, out _, ref resumeHandle);
            try
            {
                if (result != 0 && result != ErrorMoreData) break;
                int structureSize = Marshal.SizeOf<ShareInfo1>();
                for (int index = 0; index < entriesRead; index++)
                {
                    ShareInfo1 share = Marshal.PtrToStructure<ShareInfo1>(IntPtr.Add(buffer, index * structureSize));
                    if (share.Name is not null && (share.Type & 0xff) == DiskTreeShare)
                        shares.Add(Path.Combine(path, share.Name));
                }
            }
            finally
            {
                if (buffer != IntPtr.Zero) NetApiBufferFree(buffer);
            }
        } while (result == ErrorMoreData);

        if (result == 0) return shares.OrderBy(item => item, StringComparer.OrdinalIgnoreCase).ToArray();
        int netShareError = result;
        try
        {
            return EnumerateNetworkResourceShares(path);
        }
        catch (Win32Exception exception)
        {
            throw new IOException(
                $"Could not list shares on {path}. NetShareEnum failed: {new Win32Exception(netShareError).Message} Network resource enumeration failed: {exception.Message}",
                exception);
        }
    }

    private static string[] EnumerateNetworkResourceShares(string serverPath)
    {
        string normalizedServer = serverPath.TrimEnd('\\');
        nint remoteName = Marshal.StringToHGlobalUni(normalizedServer);
        nint enumeration = 0;
        bool opened = false;
        try
        {
            var container = new NetworkResource
            {
                Scope = ResourceGlobalNet,
                Type = ResourceTypeDisk,
                DisplayType = ResourceDisplayTypeServer,
                Usage = ResourceUsageContainer,
                RemoteName = remoteName
            };
            int result = WNetOpenEnum(ResourceGlobalNet, ResourceTypeDisk, 0, ref container, out enumeration);
            if (result != 0) throw new Win32Exception(result);
            opened = true;

            var shares = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            uint bufferSize = 16 * 1024;
            while (true)
            {
                nint buffer = Marshal.AllocHGlobal(checked((int)bufferSize));
                uint entryCount = uint.MaxValue;
                uint availableSize = bufferSize;
                try
                {
                    result = WNetEnumResource(enumeration, ref entryCount, buffer, ref availableSize);
                    if (result == ErrorMoreData)
                    {
                        bufferSize = Math.Max(availableSize, checked(bufferSize * 2));
                        continue;
                    }
                    if (result == ErrorNoMoreItems) break;
                    if (result != 0) throw new Win32Exception(result);

                    int structureSize = Marshal.SizeOf<NetworkResource>();
                    for (int index = 0; index < entryCount; index++)
                    {
                        NetworkResource resource = Marshal.PtrToStructure<NetworkResource>(IntPtr.Add(buffer, checked(index * structureSize)));
                        if (resource.Type != ResourceTypeDisk || resource.DisplayType != ResourceDisplayTypeShare || resource.RemoteName == 0) continue;
                        string? sharePath = Marshal.PtrToStringUni(resource.RemoteName);
                        if (string.IsNullOrWhiteSpace(sharePath)) continue;
                        string[] segments = sharePath.Trim('\\').Split('\\', StringSplitOptions.RemoveEmptyEntries);
                        if (segments.Length == 2 && string.Equals($"\\\\{segments[0]}", normalizedServer, StringComparison.OrdinalIgnoreCase))
                            shares.Add(Path.Combine(normalizedServer, segments[1]));
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            return shares.OrderBy(item => item, StringComparer.OrdinalIgnoreCase).ToArray();
        }
        finally
        {
            if (opened)
            {
                int closeResult = WNetCloseEnum(enumeration);
                if (closeResult != 0) Log.Debug("WNetCloseEnum returned {Result} for {ServerPath}", closeResult, serverPath);
            }
            Marshal.FreeHGlobal(remoteName);
        }
    }

    public static bool IsServerRoot(string path) => path.StartsWith(@"\\", StringComparison.Ordinal) &&
        path.Trim('\\').Split('\\', StringSplitOptions.RemoveEmptyEntries).Length == 1;

    public static bool IsHiddenServerShare(string serverPath, string sharePath) => IsServerRoot(serverPath) &&
        GetPathLeaf(sharePath).EndsWith('$');

    public static string[] DiscoverNetworkServers(CancellationToken cancellationToken)
    {
        var servers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        nint resumeHandle = 0;
        int result;
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            IntPtr buffer = IntPtr.Zero;
            result = NetServerEnum(null, 101, out buffer, uint.MaxValue, out uint entriesRead, out _, ServerTypeAll, null, ref resumeHandle);
            try
            {
                if (result != 0 && result != ErrorMoreData) throw new Win32Exception(result);
                int structureSize = Marshal.SizeOf<ServerInfo101>();
                for (int index = 0; index < entriesRead; index++)
                {
                    ServerInfo101 server = Marshal.PtrToStructure<ServerInfo101>(IntPtr.Add(buffer, index * structureSize));
                    if (!string.IsNullOrWhiteSpace(server.Name)) servers.Add($@"\\{server.Name}");
                }
            }
            finally
            {
                if (buffer != IntPtr.Zero) NetApiBufferFree(buffer);
            }
        } while (result == ErrorMoreData);
        return servers.OrderBy(server => server, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    public static string GetPathLeaf(string path)
    {
        string trimmed = path.TrimEnd('\\', '/');
        int separator = trimmed.LastIndexOfAny(['\\', '/']);
        return separator >= 0 ? trimmed[(separator + 1)..] : trimmed;
    }

    private const int ErrorMoreData = 234;
    private const int ErrorNoMoreItems = 259;
    private const uint DiskTreeShare = 0;
    private const uint ServerTypeAll = 0xFFFFFFFF;
    private const uint ResourceGlobalNet = 2;
    private const uint ResourceTypeDisk = 1;
    private const uint ResourceDisplayTypeServer = 2;
    private const uint ResourceDisplayTypeShare = 3;
    private const uint ResourceUsageContainer = 2;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NetworkResource
    {
        public uint Scope;
        public uint Type;
        public uint DisplayType;
        public uint Usage;
        public nint LocalName;
        public nint RemoteName;
        public nint Comment;
        public nint Provider;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ServerInfo101
    {
        public uint PlatformId;
        [MarshalAs(UnmanagedType.LPWStr)] public string? Name;
        public uint VersionMajor;
        public uint VersionMinor;
        public uint Type;
        [MarshalAs(UnmanagedType.LPWStr)] public string? Comment;
    }

    [DllImport("Netapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int NetServerEnum(string? serverName, int level, out IntPtr buffer, uint preferredMaximumLength,
        out uint entriesRead, out uint totalEntries, uint serverType, string? domain, ref nint resumeHandle);

    [DllImport("Netapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int NetShareEnum(string serverName, int level, out IntPtr buffer, uint preferredMaximumLength,
        out uint entriesRead, out uint totalEntries, ref uint resumeHandle);

    [DllImport("Netapi32.dll")]
    private static extern int NetApiBufferFree(IntPtr buffer);

    [DllImport("Mpr.dll", CharSet = CharSet.Unicode)]
    private static extern int WNetOpenEnum(uint scope, uint type, uint usage, ref NetworkResource resource, out nint enumeration);

    [DllImport("Mpr.dll")]
    private static extern int WNetEnumResource(nint enumeration, ref uint entryCount, nint buffer, ref uint bufferSize);

    [DllImport("Mpr.dll")]
    private static extern int WNetCloseEnum(nint enumeration);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShareInfo1
    {
        [MarshalAs(UnmanagedType.LPWStr)] public string? Name;
        public uint Type;
        [MarshalAs(UnmanagedType.LPWStr)] public string? Remark;
    }

    public static Icon GetIcon(string path, bool directory)
    {
        if (!directory)
        {
            try
            {
                Icon? icon = Icon.ExtractAssociatedIcon(path);
                if (icon is not null) return (Icon)icon.Clone();
            }
            catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException or ExternalException)
            {
                Log.Debug(exception, "Unable to read the shell icon for {FilePath}", path);
            }
        }
        return (Icon)SystemIcons.Application.Clone();
    }

    public static string FormatSize(long? length) => length is null ? string.Empty :
        length.Value >= 1024L * 1024 * 1024 ? $"{length.Value / (1024d * 1024 * 1024):N2} GB" :
        length.Value >= 1024L * 1024 ? $"{length.Value / (1024d * 1024):N2} MB" :
        length.Value >= 1024 ? $"{length.Value / 1024d:N1} KB" : $"{length.Value:N0} B";

    public static string GetNonCollidingPath(string folder, string fileName)
    {
        string candidate = System.IO.Path.Combine(folder, fileName);
        if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
        string name = System.IO.Path.GetFileNameWithoutExtension(fileName);
        string extension = System.IO.Path.GetExtension(fileName);
        for (int suffix = 2; ; suffix++)
        {
            candidate = System.IO.Path.Combine(folder, $"{name} ({suffix}){extension}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
        }
    }

    public static DataObject CreateFileDropData(IEnumerable<string> paths)
    {
        string[] fullPaths = paths.Select(System.IO.Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (fullPaths.Length == 0) throw new ArgumentException("At least one file is required for drag and drop.", nameof(paths));
        var data = new DataObject();
        data.SetData(DataFormats.FileDrop, fullPaths);
        return data;
    }

    public static void OpenInExplorer(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string fullPath = System.IO.Path.GetFullPath(path);
        bool isDirectory = Directory.Exists(fullPath);
        if (!isDirectory && !File.Exists(fullPath)) throw new FileNotFoundException("The selected file or folder no longer exists.", fullPath);
        string arguments = isDirectory ? $"\"{fullPath}\"" : $"/select,\"{fullPath}\"";
        Process.Start(new ProcessStartInfo("explorer.exe", arguments) { UseShellExecute = true });
    }
}

internal static class BrowserContextMenu
{
    public static void ShowTemporary(Control owner, ContextMenuStrip menu, Point location)
    {
        menu.Closed += (_, _) =>
        {
            if (owner.IsDisposed || !owner.IsHandleCreated) return;
            try
            {
                owner.BeginInvoke((Action)(() =>
                {
                    if (!menu.IsDisposed) menu.Dispose();
                }));
            }
            catch (InvalidOperationException exception)
            {
                Log.Debug(exception, "Could not defer disposal of a closed browser context menu");
            }
        };
        menu.Show(owner, location);
    }
}

internal sealed class BrowserListViewComparer(int column, bool ascending) : System.Collections.IComparer
{
    public int Compare(object? x, object? y)
    {
        BrowserFileEntry? first = (x as ListViewItem)?.Tag as BrowserFileEntry;
        BrowserFileEntry? second = (y as ListViewItem)?.Tag as BrowserFileEntry;
        if (first is null || second is null) return 0;
        int result = column switch
        {
            0 => StringComparer.CurrentCultureIgnoreCase.Compare(first.Name, second.Name),
            1 => StringComparer.CurrentCultureIgnoreCase.Compare(first.Type, second.Type),
            2 => Nullable.Compare(first.Size, second.Size),
            3 => first.Modified.CompareTo(second.Modified),
            4 => first.Created.CompareTo(second.Created),
            5 => first.Attributes.CompareTo(second.Attributes),
            _ => StringComparer.CurrentCultureIgnoreCase.Compare(first.Path, second.Path)
        };
        return ascending ? result : -result;
    }
}

public sealed class LocalFileTransferCompletedEventArgs(string[] sourcePaths, string destination) : EventArgs
{
    public IReadOnlyList<string> SourcePaths { get; } = sourcePaths;
    public string Destination { get; } = destination;
}

public static class FileTransferNotifications
{
    public static event EventHandler<LocalFileTransferCompletedEventArgs>? Completed;

    public static void Publish(string[] sourcePaths, string destination) =>
        Completed?.Invoke(null, new LocalFileTransferCompletedEventArgs(sourcePaths, destination));
}

internal sealed class FileTransferPromptDocument : Form
{
    private readonly string[] _sourcePaths;
    private readonly string _destination;
    private readonly Action<Exception, string> _report;
    private readonly Label _status = new() { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(8) };

    public FileTransferPromptDocument(IEnumerable<string> sourcePaths, string destination, Action<Exception, string> report)
    {
        _sourcePaths = sourcePaths.Select(System.IO.Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        _destination = System.IO.Path.GetFullPath(destination);
        _report = report;
        if (_sourcePaths.Length == 0) throw new ArgumentException("At least one source file is required.", nameof(sourcePaths));
        if (!Directory.Exists(_destination)) throw new DirectoryNotFoundException($"The destination folder no longer exists: {_destination}");
        Text = "Copy or move files";
        Size = new Size(520, 240);
        MinimumSize = new Size(420, 200);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 3 };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Text = $"Transfer {_sourcePaths.Length:N0} selected file(s) to:{Environment.NewLine}{_destination}{Environment.NewLine}{Environment.NewLine}Existing names are preserved by adding a numbered suffix; files are never overwritten.",
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 0);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        buttons.Controls.Add(CreateButton("Cancel", (_, _) => Close()));
        buttons.Controls.Add(CreateButton("Move", async (_, _) => await TransferAsync(move: true)));
        buttons.Controls.Add(CreateButton("Copy", async (_, _) => await TransferAsync(move: false)));
        layout.Controls.Add(buttons, 0, 1);
        layout.Controls.Add(_status, 0, 2);
        Controls.Add(layout);
    }

    private static Button CreateButton(string label, EventHandler handler)
    {
        var button = new Button { Text = label, AutoSize = true };
        button.Click += handler;
        return button;
    }

    private async Task TransferAsync(bool move)
    {
        try
        {
            string[] results = await Task.Run(() =>
            {
                var transferred = new List<string>(_sourcePaths.Length);
                foreach (string source in _sourcePaths)
                {
                    if (!File.Exists(source)) throw new FileNotFoundException("A selected source file no longer exists.", source);
                    if (string.Equals(System.IO.Path.GetDirectoryName(source), _destination, StringComparison.OrdinalIgnoreCase))
                        throw new IOException($"The file is already in the destination folder: {System.IO.Path.GetFileName(source)}");
                    string destination = BrowserFileSystem.GetNonCollidingPath(_destination, System.IO.Path.GetFileName(source));
                    if (move) File.Move(source, destination);
                    else File.Copy(source, destination, overwrite: false);
                    transferred.Add(destination);
                }
                return transferred.ToArray();
            });
            _status.Text = $"{(move ? "Moved" : "Copied")} {results.Length:N0} file(s).";
            Log.Information("{Operation} {FileCount} files to {DestinationFolder}", move ? "Moved" : "Copied", results.Length, _destination);
            FileTransferNotifications.Publish(_sourcePaths, _destination);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Log.Error(exception, "File transfer to {DestinationFolder} failed", _destination);
            FileTransferNotifications.Publish(_sourcePaths, _destination);
            _status.Text = $"Transfer failed: {exception.Message}";
            _report(exception, move ? "Move selected files" : "Copy selected files");
        }
    }
}
