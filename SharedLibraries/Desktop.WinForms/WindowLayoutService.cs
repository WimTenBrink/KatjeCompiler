namespace Desktop.WinForms;

public sealed class WindowLayoutService
{
    private readonly string _layoutPath;
    private readonly object _sync = new();
    private readonly Dictionary<string, WindowPlacement> _placements;
    private readonly Dictionary<Form, string> _layoutKeys = [];
    private readonly Dictionary<Form, System.Windows.Forms.Timer> _saveTimers = [];
    private readonly HashSet<Control> _trackedControlTrees = [];
    private readonly HashSet<SplitContainer> _trackedSplitters = [];

    public WindowLayoutService(string layoutPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(layoutPath);
        _layoutPath = Path.GetFullPath(layoutPath);
        _placements = LoadPlacements(_layoutPath);
    }

    public void RestoreAndTrack(Form form, string key, FormWindowState defaultState = FormWindowState.Normal,
        string? sharedSizeKey = null)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (form.IsDisposed) throw new ObjectDisposedException(form.Name);
        if (form.MdiParent is not null)
        {
            form.MinimumSize = new Size(600, 400);
            form.Size = new Size(800, 600);
        }

        TabControl? tabs = form.Controls.OfType<TabControl>().FirstOrDefault();
        WindowPlacement? sharedSize = sharedSizeKey is not null &&
            _placements.TryGetValue(GetSharedSizeKey(sharedSizeKey), out WindowPlacement? savedSize) && IsValid(savedSize)
            ? savedSize : null;
        if (_placements.TryGetValue(key, out WindowPlacement? placement) && IsValid(placement))
        {
            form.StartPosition = FormStartPosition.Manual;
            form.WindowState = FormWindowState.Normal;
            Rectangle bounds = RectangleFrom(placement);
            if (sharedSize is not null) bounds.Size = new Size(sharedSize.Width, sharedSize.Height);
            form.Bounds = ClampToVisibleArea(form, bounds);
            if (tabs is not null && placement.SelectedTab is int selectedTab && selectedTab >= 0 && selectedTab < tabs.TabPages.Count)
                tabs.SelectedIndex = selectedTab;
            form.WindowState = placement.Maximized ? FormWindowState.Maximized : FormWindowState.Normal;
        }
        else
        {
            if (sharedSize is not null)
                form.Size = ClampToVisibleArea(form, new Rectangle(form.Location,
                    new Size(sharedSize.Width, sharedSize.Height))).Size;
            form.WindowState = defaultState;
        }

        WinFormsDocumentStyler.Apply(form);
        var timer = new System.Windows.Forms.Timer { Interval = 350 };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            SavePlacement(form, key, sharedSizeKey, tabs);
        };
        _saveTimers.Add(form, timer);
        _layoutKeys.Add(form, key);
        form.Move += OnPlacementChanged;
        form.Resize += OnPlacementChanged;
        if (tabs is not null) tabs.SelectedIndexChanged += OnPlacementChanged;
        TrackSplitters(form);
        form.FormClosed += (_, _) =>
        {
            timer.Stop();
            SavePlacement(form, key, sharedSizeKey, tabs);
            form.Move -= OnPlacementChanged;
            form.Resize -= OnPlacementChanged;
            if (tabs is not null) tabs.SelectedIndexChanged -= OnPlacementChanged;
            timer.Dispose();
            _saveTimers.Remove(form);
            _layoutKeys.Remove(form);
        };

        void OnPlacementChanged(object? sender, EventArgs e)
        {
            if (form.WindowState == FormWindowState.Minimized) return;
            timer.Stop();
            timer.Start();
        }
    }

    public void RestoreSelectedTab(Form form)
    {
        ArgumentNullException.ThrowIfNull(form);
        if (form.IsDisposed || !_layoutKeys.TryGetValue(form, out string? key) ||
            !_placements.TryGetValue(key, out WindowPlacement? placement) ||
            placement.SelectedTab is not int selectedTab) return;
        TabControl? tabs = form.Controls.OfType<TabControl>().FirstOrDefault();
        if (tabs is not null && selectedTab >= 0 && selectedTab < tabs.TabPages.Count)
            tabs.SelectedIndex = selectedTab;
    }

    public void TrackSplitterDistance(Form form, SplitContainer splitter, string key, int defaultDistance)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(splitter);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (form.IsDisposed) throw new ObjectDisposedException(form.Name);
        if (defaultDistance <= 0) throw new ArgumentOutOfRangeException(nameof(defaultDistance));
        TrackSplitterSafety(splitter);

        string layoutKey = GetSplitterDistanceKey(key);
        int savedDistance = _placements.TryGetValue(layoutKey, out WindowPlacement? placement) &&
            placement.Height == 1 && placement.Width > 0 ? placement.Width : defaultDistance;
        bool applyingDistance = false;
        var timer = new System.Windows.Forms.Timer { Interval = 350 };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            SaveDistance();
        };
        form.Shown += OnFormShown;
        splitter.SizeChanged += OnSplitterSizeChanged;
        splitter.SplitterMoved += OnSplitterMoved;
        form.FormClosed += OnFormClosed;

        void ApplySavedDistance()
        {
            if (form.IsDisposed || splitter.IsDisposed) return;
            int extent = splitter.Orientation == Orientation.Vertical ? splitter.Width : splitter.Height;
            if (extent <= splitter.Panel1MinSize + splitter.Panel2MinSize + splitter.SplitterWidth) return;
            int maximumDistance = extent - splitter.Panel2MinSize - splitter.SplitterWidth;
            if (maximumDistance < splitter.Panel1MinSize) return;
            int distance = Math.Clamp(savedDistance, splitter.Panel1MinSize, maximumDistance);
            if (splitter.SplitterDistance == distance) return;
            applyingDistance = true;
            try
            {
                splitter.SplitterDistance = distance;
            }
            finally
            {
                applyingDistance = false;
            }
        }

        void SaveDistance()
        {
            if (form.IsDisposed || splitter.IsDisposed) return;
            int extent = splitter.Orientation == Orientation.Vertical ? splitter.Width : splitter.Height;
            if (extent <= splitter.Panel1MinSize + splitter.Panel2MinSize + splitter.SplitterWidth) return;
            savedDistance = splitter.SplitterDistance;
            lock (_sync)
            {
                _placements[layoutKey] = new WindowPlacement(0, 0, savedDistance, 1, false);
                try
                {
                    PersistPlacements();
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    Log.Error(exception, "Unable to save splitter layout for {SplitterKey}", key);
                }
            }
        }

        void OnFormShown(object? sender, EventArgs e) => ApplySavedDistance();
        void OnSplitterSizeChanged(object? sender, EventArgs e) => ApplySavedDistance();
        void OnSplitterMoved(object? sender, SplitterEventArgs e)
        {
            if (applyingDistance) return;
            savedDistance = splitter.SplitterDistance;
            timer.Stop();
            timer.Start();
        }
        void OnFormClosed(object? sender, FormClosedEventArgs e)
        {
            timer.Stop();
            SaveDistance();
            timer.Dispose();
            form.Shown -= OnFormShown;
            splitter.SizeChanged -= OnSplitterSizeChanged;
            splitter.SplitterMoved -= OnSplitterMoved;
            form.FormClosed -= OnFormClosed;
        }
    }

    private void TrackSplitters(Control root)
    {
        if (!_trackedControlTrees.Add(root)) return;
        root.ControlAdded += (_, e) =>
        {
            if (e.Control is { } child) TrackSplitters(child);
        };
        root.Disposed += (_, _) => _trackedControlTrees.Remove(root);
        if (root is SplitContainer splitter) TrackSplitterSafety(splitter);
        foreach (Control child in root.Controls) TrackSplitters(child);
    }

    private void TrackSplitterSafety(SplitContainer splitter)
    {
        if (!_trackedSplitters.Add(splitter)) return;
        int requestedPanel1Minimum = splitter.Panel1MinSize;
        int requestedPanel2Minimum = splitter.Panel2MinSize;
        int requestedDistance = splitter.SplitterDistance;
        bool applying = false;

        void ApplySafeLayout()
        {
            if (splitter.IsDisposed || splitter.Disposing) return;
            requestedPanel1Minimum = Math.Max(requestedPanel1Minimum, splitter.Panel1MinSize);
            requestedPanel2Minimum = Math.Max(requestedPanel2Minimum, splitter.Panel2MinSize);
            int extent = splitter.Orientation == Orientation.Vertical ? splitter.ClientSize.Width : splitter.ClientSize.Height;
            int available = extent - splitter.SplitterWidth;
            if (available < 0) return;

            int panel1Minimum = requestedPanel1Minimum;
            int panel2Minimum = requestedPanel2Minimum;
            long minimumTotal = (long)panel1Minimum + panel2Minimum;
            if (minimumTotal > available)
            {
                panel1Minimum = minimumTotal == 0 ? 0 : (int)((long)available * panel1Minimum / minimumTotal);
                panel2Minimum = available - panel1Minimum;
            }
            int distance = Math.Clamp(requestedDistance, panel1Minimum, available - panel2Minimum);
            applying = true;
            try
            {
                if (splitter.Panel1MinSize != 0) splitter.Panel1MinSize = 0;
                if (splitter.Panel2MinSize != 0) splitter.Panel2MinSize = 0;
                if (splitter.SplitterDistance != distance) splitter.SplitterDistance = distance;
                if (splitter.Panel1MinSize != panel1Minimum) splitter.Panel1MinSize = panel1Minimum;
                if (splitter.Panel2MinSize != panel2Minimum) splitter.Panel2MinSize = panel2Minimum;
            }
            finally
            {
                applying = false;
            }
        }

        splitter.SizeChanged += (_, _) => ApplySafeLayout();
        splitter.SplitterMoved += (_, _) =>
        {
            if (!applying) requestedDistance = splitter.SplitterDistance;
        };
        splitter.Disposed += (_, _) => _trackedSplitters.Remove(splitter);
        ApplySafeLayout();
    }

    private void SavePlacement(Form form, string key, string? sharedSizeKey, TabControl? tabs)
    {
        if (form.IsDisposed || form.WindowState == FormWindowState.Minimized) return;
        Rectangle bounds = form.WindowState == FormWindowState.Normal ? form.Bounds : form.RestoreBounds;
        if (bounds.Width <= 0 || bounds.Height <= 0) return;

        lock (_sync)
        {
            _placements[key] = new WindowPlacement(bounds.X, bounds.Y, bounds.Width, bounds.Height,
                form.WindowState == FormWindowState.Maximized, tabs?.SelectedIndex);
            if (sharedSizeKey is not null)
                _placements[GetSharedSizeKey(sharedSizeKey)] = new WindowPlacement(0, 0, bounds.Width, bounds.Height, false);
            try
            {
                PersistPlacements();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Log.Error(exception, "Unable to save window layout for {WindowKey}", key);
            }
        }
    }

    private static Dictionary<string, WindowPlacement> LoadPlacements(string path)
    {
        if (!File.Exists(path)) return new Dictionary<string, WindowPlacement>(StringComparer.Ordinal);
        try
        {
            byte[] json = File.ReadAllBytes(path);
            return JsonSerializer.Deserialize(json, WindowLayoutJsonContext.Default.DictionaryStringWindowPlacement)
                ?? new Dictionary<string, WindowPlacement>(StringComparer.Ordinal);
        }
        catch (JsonException exception)
        {
            Log.Warning(exception, "Saved window layout is invalid; default window positions will be used");
            return new Dictionary<string, WindowPlacement>(StringComparer.Ordinal);
        }
        catch (IOException exception)
        {
            Log.Warning(exception, "Saved window layout could not be read; default window positions will be used");
            return new Dictionary<string, WindowPlacement>(StringComparer.Ordinal);
        }
    }

    private void PersistPlacements()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_layoutPath)!);
        string temporaryPath = _layoutPath + ".tmp";
        try
        {
            byte[] json = JsonSerializer.SerializeToUtf8Bytes(_placements,
                WindowLayoutJsonContext.Default.DictionaryStringWindowPlacement);
            File.WriteAllBytes(temporaryPath, json);
            if (File.Exists(_layoutPath)) File.Replace(temporaryPath, _layoutPath, null);
            else File.Move(temporaryPath, _layoutPath);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    private static string GetSharedSizeKey(string key) => $"$shared-size:{key}";

    private static string GetSplitterDistanceKey(string key) => $"$splitter-distance:{key}";

    private static Rectangle RectangleFrom(WindowPlacement placement) =>
        new(placement.X, placement.Y, placement.Width, placement.Height);

    private static bool IsValid(WindowPlacement placement) =>
        placement.Width >= 200 && placement.Height >= 150 && placement.Width <= 20000 && placement.Height <= 20000;

    private static Rectangle ClampToVisibleArea(Form form, Rectangle bounds)
    {
        Rectangle area;
        if (form.MdiParent is Form parent)
        {
            area = parent.ClientRectangle;
        }
        else
        {
            Screen? screen = Screen.AllScreens.FirstOrDefault(candidate => candidate.WorkingArea.IntersectsWith(bounds));
            area = (screen ?? Screen.PrimaryScreen ?? Screen.AllScreens[0]).WorkingArea;
        }

        int minimumWidth = form.MdiParent is null ? 320 : form.MinimumSize.Width;
        int minimumHeight = form.MdiParent is null ? 240 : form.MinimumSize.Height;
        int width = Math.Clamp(bounds.Width, minimumWidth, Math.Max(minimumWidth, area.Width));
        int height = Math.Clamp(bounds.Height, minimumHeight, Math.Max(minimumHeight, area.Height));
        int x = Math.Clamp(bounds.X, area.Left, Math.Max(area.Left, area.Right - width));
        int y = Math.Clamp(bounds.Y, area.Top, Math.Max(area.Top, area.Bottom - height));
        return new Rectangle(x, y, width, height);
    }

    internal sealed record WindowPlacement(int X, int Y, int Width, int Height, bool Maximized, int? SelectedTab = null);
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Dictionary<string, WindowLayoutService.WindowPlacement>))]
internal partial class WindowLayoutJsonContext : JsonSerializerContext;
