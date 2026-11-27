namespace KatjeCompiler.UI;

public sealed class SystemInformationDocumentForm : Form
{
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly LiveChartControl _applicationCpuChart = new("Application CPU", "% of total logical-processor capacity", 100, "Application");
    private readonly LiveChartControl _diskChart = new("Application process I/O", "Bytes per second", null, "Read", "Write");
    private readonly LiveChartControl _memoryChart = new("Application memory", "MiB", null, "Working set", "Private bytes");
    private readonly Label _status = new() { AutoSize = true, Padding = new Padding(8, 4, 8, 4), Text = "Sampling system counters every second." };
    private readonly FlowLayoutPanel _processorCharts = CreateFlowPanel();
    private readonly FlowLayoutPanel _networkCharts = CreateFlowPanel();
    private readonly DataGridView _networkGrid = CreateGrid();
    private readonly DataGridView _diskGrid = CreateGrid();
    private readonly DataGridView _processGrid = CreateGrid();
    private readonly DataGridView _garbageCollectionGrid = CreateGrid();
    private readonly LiveChartControl _processCpuChart = new("Running process CPU", "% of total logical-processor capacity", 100, "System processes");
    private readonly LiveChartControl _managedHeapChart = new("Managed heap", "MiB", null, "Heap", "Fragmented");
    private readonly LiveChartControl _allocationRateChart = new("Managed allocations", "MiB per second", null, "Allocated");
    private readonly Label _processStatus = new() { AutoSize = true, Padding = new Padding(6) };
    private readonly Dictionary<string, NetworkAdapterSample> _networkSamples = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, LiveChartControl> _processorSeries = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, TimeSpan> _previousProcessCpuTimes = [];
    private readonly Process _process = Process.GetCurrentProcess();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    private CpuProcessorSample[]? _previousProcessors;
    private DateTimeOffset _previousSampleUtc;
    private TimeSpan _previousProcessCpu;
    private string? _networkAdapterSignature;
    private long _previousReadBytes;
    private long _previousWrittenBytes;
    private long _previousAllocatedBytes;
    private bool _hasPreviousDiskSample;
    private bool _hasPreviousGarbageCollectionSample;
    private bool _storageLoaded;
    private string? _lastSamplingError;
    private int _sampling;
    private int _storageLoading;

    public SystemInformationDocumentForm()
    {
        Text = "System Information and Application Diagnostics";
        MinimumSize = new Size(800, 600);
        Size = new Size(1100, 760);
        ShowIcon = true;
        BuildDocument();
        Shown += (_, _) => StartSampling();
        FormClosed += (_, _) =>
        {
            _timer.Stop();
            _timer.Dispose();
            if (Volatile.Read(ref _sampling) == 0) _process.Dispose();
            else _ = DisposeProcessAfterSamplingAsync();
        };
    }

    private void BuildDocument()
    {
        var processorTab = new TabPage("CPU");
        processorTab.Controls.Add(BuildProcessorPage());
        var networkTab = new TabPage("Networks");
        networkTab.Controls.Add(BuildNetworkPage());
        var diskTab = new TabPage("Disk usage");
        diskTab.Controls.Add(BuildDiskPage());
        var memoryTab = new TabPage("Memory");
        memoryTab.Controls.Add(BuildMemoryPage());
        var processTab = new TabPage("Running processes");
        processTab.Controls.Add(BuildProcessPage());
        var garbageCollectionTab = new TabPage("Garbage collector");
        garbageCollectionTab.Controls.Add(BuildGarbageCollectionPage());

        _tabs.TabPages.Add(BuildOverviewPage());
        _tabs.TabPages.Add(processorTab);
        _tabs.TabPages.Add(networkTab);
        _tabs.TabPages.Add(diskTab);
        _tabs.TabPages.Add(memoryTab);
        _tabs.TabPages.Add(processTab);
        _tabs.TabPages.Add(garbageCollectionTab);
        _tabs.TabPages.Add(BuildOperatingSystemPage());
        _tabs.TabPages.Add(BuildDisplayPage());
        _tabs.TabPages.Add(BuildRuntimePage());
        _tabs.TabPages.Add(BuildStoragePage());

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(8) };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(_tabs, 0, 0);
        layout.Controls.Add(_status, 0, 1);
        Controls.Add(layout);
        _timer.Tick += async (_, _) => await SampleInBackgroundAsync();
    }

    private TabPage BuildOverviewPage()
    {
        var page = new TabPage("System information");
        string? cpuName = ReadRegistryString(Registry.LocalMachine, @"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString");
        string? manufacturer = ReadRegistryString(Registry.LocalMachine, @"HARDWARE\DESCRIPTION\System\BIOS", "SystemManufacturer");
        string? model = ReadRegistryString(Registry.LocalMachine, @"HARDWARE\DESCRIPTION\System\BIOS", "SystemProductName");
        ulong memoryBytes = GetInstalledMemoryBytes();
        var table = CreateInformationTable();
        AddInfo(table, "Computer", Environment.MachineName);
        AddInfo(table, "Manufacturer / model", JoinValues(manufacturer, model));
        AddInfo(table, "Processor", cpuName ?? "Not reported by system firmware");
        AddInfo(table, "Logical processors", Environment.ProcessorCount.ToString(CultureInfo.CurrentCulture));
        AddInfo(table, "Installed memory", FormatBytes(memoryBytes));
        AddInfo(table, "Operating system", RuntimeInformation.OSDescription);
        AddInfo(table, "System architecture", RuntimeInformation.OSArchitecture.ToString());
        AddInfo(table, "Application", Application.ProductName is { Length: > 0 } name ? name : AppDomain.CurrentDomain.FriendlyName);
        AddInfo(table, "Application version", Application.ProductVersion ?? "Unknown");
        AddInfo(table, "Application process ID", Environment.ProcessId.ToString(CultureInfo.CurrentCulture));
        AddInfo(table, "Application start time", SafeProcessStartTime());
        AddInfo(table, "Managed GC heap", FormatBytes(GC.GetGCMemoryInfo().HeapSizeBytes));
        AddInfo(table, "Network adapters", "See the Networks tab for live adapter details");
        AddInfo(table, "Display devices", Screen.AllScreens.Length.ToString(CultureInfo.CurrentCulture));
        page.Controls.Add(WrapInScrollPanel(table));
        return page;
    }

    private Control BuildProcessorPage()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(10) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 250));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(_applicationCpuChart, 0, 0);
        layout.Controls.Add(new Label
        {
            AutoSize = true,
            Text = "Per-logical-processor charts show total system utilization. Windows' standard process counters report this app's total CPU time, not an accurate per-core split; the application chart is normalized to total machine capacity.",
            Padding = new Padding(4, 8, 4, 8)
        }, 0, 1);
        _processorCharts.Dock = DockStyle.Fill;
        _processorCharts.AutoScroll = true;
        layout.Controls.Add(_processorCharts, 0, 2);
        return layout;
    }

    private Control BuildNetworkPage()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(8) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        layout.Controls.Add(new Label
        {
            AutoSize = true,
            Text = "Per-adapter counters are system-wide IPv4 traffic, not traffic attributed only to this application.",
            Padding = new Padding(4, 4, 4, 8)
        }, 0, 0);
        _networkGrid.Columns.Add(CreateTextColumn("Adapter", 180));
        _networkGrid.Columns.Add(CreateTextColumn("Status", 100));
        _networkGrid.Columns.Add(CreateTextColumn("Received", 130));
        _networkGrid.Columns.Add(CreateTextColumn("Sent", 130));
        _networkGrid.Columns.Add(CreateTextColumn("Receive rate", 130));
        _networkGrid.Columns.Add(CreateTextColumn("Send rate", 130));
        _networkGrid.Columns.Add(CreateTextColumn("Addresses", 240));
        layout.Controls.Add(_networkGrid, 0, 1);
        _networkCharts.Dock = DockStyle.Fill;
        _networkCharts.AutoScroll = true;
        layout.Controls.Add(_networkCharts, 0, 2);
        return layout;
    }

    private Control BuildDiskPage()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(10) };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 52));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 48));
        layout.Controls.Add(_diskChart, 0, 0);
        layout.Controls.Add(new Label
        {
            AutoSize = true,
            Text = "Process I/O counters are application-specific and can include cached or redirected I/O; Windows does not expose a simple per-process physical-disk rate through this interface.",
            Padding = new Padding(4, 6, 4, 8)
        }, 0, 1);
        _diskGrid.Columns.Add(CreateTextColumn("Process I/O", 190));
        _diskGrid.Columns.Add(CreateTextColumn("Total", 190));
        _diskGrid.Columns.Add(CreateTextColumn("Current rate", 190));
        layout.Controls.Add(_diskGrid, 0, 2);
        return layout;
    }

    private Control BuildMemoryPage()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(10) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 270));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(_memoryChart, 0, 0);
        var table = CreateInformationTable();
        AddInfo(table, "Application working set", FormatBytes(_process.WorkingSet64));
        AddInfo(table, "Application private bytes", FormatBytes(_process.PrivateMemorySize64));
        AddInfo(table, "Application virtual memory", FormatBytes(_process.VirtualMemorySize64));
        AddInfo(table, "Application peak working set", FormatBytes(_process.PeakWorkingSet64));
        AddInfo(table, "Installed physical memory", FormatBytes(GetInstalledMemoryBytes()));
        AddInfo(table, "Available physical memory", "Sampling...");
        AddInfo(table, "Memory load", "Sampling...");
        AddInfo(table, "Total page file", "Sampling...");
        AddInfo(table, "Available page file", "Sampling...");
        layout.Controls.Add(table, 0, 1);
        return layout;
    }

    private Control BuildProcessPage()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(8) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 230));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(_processCpuChart, 0, 0);
        _processStatus.Text = "System-wide process list. CPU percentages use total logical-processor capacity; protected or short-lived processes may be unavailable.";
        layout.Controls.Add(_processStatus, 0, 1);
        _processGrid.Columns.Add(CreateTextColumn("Process", 230));
        _processGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Process ID", HeaderText = "Process ID", Width = 90, ValueType = typeof(int), SortMode = DataGridViewColumnSortMode.Automatic });
        _processGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "CPU", HeaderText = "CPU", Width = 90, ValueType = typeof(double), DefaultCellStyle = { Format = "N1'%'" }, SortMode = DataGridViewColumnSortMode.Automatic });
        _processGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Working set", HeaderText = "Working set", Width = 120, ValueType = typeof(long), SortMode = DataGridViewColumnSortMode.Automatic });
        _processGrid.CellFormatting += (_, args) =>
        {
            if (_processGrid.Columns[args.ColumnIndex].Name == "Working set" && args.Value is long bytes)
            {
                args.Value = FormatBytes(bytes);
                args.FormattingApplied = true;
            }
        };
        _processGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Threads", HeaderText = "Threads", Width = 90, ValueType = typeof(int), SortMode = DataGridViewColumnSortMode.Automatic });
        _processGrid.Columns.Add(CreateTextColumn("Priority", 120));
        _processGrid.Columns.Add(CreateTextColumn("Status", 100));
        layout.Controls.Add(_processGrid, 0, 2);
        return layout;
    }

    private Control BuildGarbageCollectionPage()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(8) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 280));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var charts = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
        charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        charts.Controls.Add(_managedHeapChart, 0, 0);
        charts.Controls.Add(_allocationRateChart, 1, 0);
        layout.Controls.Add(charts, 0, 0);
        _garbageCollectionGrid.Columns.Add(CreateTextColumn("Metric", 260));
        _garbageCollectionGrid.Columns.Add(CreateTextColumn("Value", 220));
        _garbageCollectionGrid.Columns.Add(CreateTextColumn("Scope", 220));
        layout.Controls.Add(_garbageCollectionGrid, 0, 1);
        return layout;
    }

    private TabPage BuildOperatingSystemPage()
    {
        var page = new TabPage("Operating system");
        var table = CreateInformationTable();
        AddInfo(table, "OS description", RuntimeInformation.OSDescription);
        AddInfo(table, "OS architecture", RuntimeInformation.OSArchitecture.ToString());
        AddInfo(table, "64-bit operating system", Environment.Is64BitOperatingSystem.ToString());
        AddInfo(table, "System directory", Environment.SystemDirectory);
        AddInfo(table, "Windows directory", Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        AddInfo(table, "System page size", FormatBytes(Environment.SystemPageSize));
        AddInfo(table, "Machine name", Environment.MachineName);
        AddInfo(table, "User domain", Environment.UserDomainName);
        AddInfo(table, "Interactive user", Environment.UserName);
        AddInfo(table, "Time zone", TimeZoneInfo.Local.DisplayName);
        AddInfo(table, "Local time", DateTimeOffset.Now.ToString("F", CultureInfo.CurrentCulture));
        AddInfo(table, "UTC time", DateTimeOffset.UtcNow.ToString("F", CultureInfo.CurrentCulture));
        page.Controls.Add(WrapInScrollPanel(table));
        return page;
    }

    private TabPage BuildDisplayPage()
    {
        var page = new TabPage("Displays");
        var grid = CreateGrid();
        grid.Columns.Add(CreateTextColumn("Display", 180));
        grid.Columns.Add(CreateTextColumn("Bounds", 220));
        grid.Columns.Add(CreateTextColumn("Working area", 220));
        grid.Columns.Add(CreateTextColumn("Color depth", 120));
        grid.Columns.Add(CreateTextColumn("Primary", 90));
        foreach (Screen screen in Screen.AllScreens)
            grid.Rows.Add(screen.DeviceName, screen.Bounds, screen.WorkingArea, $"{screen.BitsPerPixel} bit", screen.Primary ? "Yes" : "No");
        page.Controls.Add(grid);
        return page;
    }

    private TabPage BuildRuntimePage()
    {
        var page = new TabPage("Runtime & process");
        var table = CreateInformationTable();
        AddInfo(table, ".NET runtime", RuntimeInformation.FrameworkDescription);
        AddInfo(table, "Runtime identifier", RuntimeInformation.RuntimeIdentifier);
        AddInfo(table, "Application architecture", RuntimeInformation.ProcessArchitecture.ToString());
        AddInfo(table, "64-bit process", Environment.Is64BitProcess.ToString());
        AddInfo(table, "Process name / ID", $"{_process.ProcessName} / {Environment.ProcessId}");
        AddInfo(table, "Process priority class", SafeProcessPriority());
        AddInfo(table, "Thread count", SafeProcessThreadCount());
        AddInfo(table, "Handle count", SafeProcessHandleCount());
        AddInfo(table, "Command line", Environment.CommandLine);
        AddInfo(table, "Application base directory", AppContext.BaseDirectory);
        AddInfo(table, "Current directory", Environment.CurrentDirectory);
        AddInfo(table, "Environment processor count", Environment.ProcessorCount.ToString(CultureInfo.CurrentCulture));
        page.Controls.Add(WrapInScrollPanel(table));
        return page;
    }

    private TabPage BuildStoragePage()
    {
        var page = new TabPage("Disk usage & storage");
        var grid = CreateGrid();
        grid.Columns.Add(CreateTextColumn("Volume", 130));
        grid.Columns.Add(CreateTextColumn("Label", 180));
        grid.Columns.Add(CreateTextColumn("Format", 100));
        grid.Columns.Add(CreateTextColumn("Type", 140));
        grid.Columns.Add(CreateTextColumn("Total size", 140));
        grid.Columns.Add(CreateTextColumn("Used", 140));
        grid.Columns.Add(CreateTextColumn("Used %", 90));
        grid.Columns.Add(CreateTextColumn("Available", 140));
        grid.Columns.Add(CreateTextColumn("Ready", 90));
        page.Controls.Add(grid);
        page.Enter += async (_, _) => await LoadStorageAsync(grid);
        return page;
    }

    private async Task LoadStorageAsync(DataGridView grid)
    {
        if (_storageLoaded || IsDisposed || Interlocked.CompareExchange(ref _storageLoading, 1, 0) != 0) return;
        try
        {
            StorageVolumeInfo[] volumes = await Task.Run(ReadStorageVolumes);
            if (IsDisposed || grid.IsDisposed) return;
            grid.Rows.Clear();
            foreach (StorageVolumeInfo volume in volumes)
            {
                int rowIndex = grid.Rows.Add(volume.Name, volume.Label, volume.Format, volume.Type, volume.TotalSize,
                    volume.Used, volume.Ready ? $"{volume.UsedPercent:N1}%" : string.Empty, volume.Available, volume.Ready ? "Yes" : "No");
                grid.Rows[rowIndex].DefaultCellStyle.BackColor = !volume.Ready || volume.UsedPercent >= 90
                    ? Color.MistyRose : volume.UsedPercent >= 80 ? Color.LemonChiffon : Color.Honeydew;
            }
            _storageLoaded = true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception)
        {
            if (!IsDisposed) _status.Text = $"Storage details could not be read: {exception.Message}";
            Log.Warning(exception, "Unable to read storage-volume details");
        }
        finally
        {
            Interlocked.Exchange(ref _storageLoading, 0);
        }
    }

    private static StorageVolumeInfo[] ReadStorageVolumes() => DriveInfo.GetDrives().Select(drive =>
    {
        try
        {
            bool ready = drive.IsReady;
            long totalBytes = ready ? drive.TotalSize : 0;
            long availableBytes = ready ? drive.AvailableFreeSpace : 0;
            long usedBytes = Math.Max(0, totalBytes - availableBytes);
            double usedPercent = totalBytes > 0 ? (double)usedBytes / totalBytes * 100 : 0;
            return new StorageVolumeInfo(drive.Name, ready ? drive.VolumeLabel : "", ready ? drive.DriveFormat : "",
                ready ? drive.DriveType.ToString() : DriveType.Unknown.ToString(), ready ? FormatBytes(totalBytes) : "",
                ready ? FormatBytes(usedBytes) : "", ready ? FormatBytes(availableBytes) : "", usedPercent, ready);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception)
        {
            Log.Warning(exception, "Unable to inspect storage volume {VolumeName}", drive.Name);
            return new StorageVolumeInfo(drive.Name, "", "", "Unavailable", "", "", "", 0, false);
        }
    }).ToArray();

    private void StartSampling()
    {
        SampleStaticData();
        _timer.Start();
        _ = SampleInBackgroundAsync();
    }

    private void SampleStaticData()
    {
        _diskGrid.Rows.Clear();
        _diskGrid.Rows.Add("Bytes read", FormatBytes(0), "Sampling...");
        _diskGrid.Rows.Add("Bytes written", FormatBytes(0), "Sampling...");
        _status.Text = $"Live system counters · Process {Environment.ProcessId} · Updated {DateTimeOffset.Now:T}";
    }

    private async Task SampleInBackgroundAsync()
    {
        if (IsDisposed || !IsHandleCreated || Interlocked.CompareExchange(ref _sampling, 1, 0) != 0) return;
        SystemInformationSample sample;
        try
        {
            sample = await Task.Run(CaptureSample);
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or ExternalException or IOException or NetworkInformationException or UnauthorizedAccessException)
        {
            PostSamplingError(exception);
            return;
        }

        if (IsDisposed || !IsHandleCreated)
        {
            Interlocked.Exchange(ref _sampling, 0);
            return;
        }
        try
        {
            BeginInvoke(new Action(() =>
            {
                try { ApplySample(sample); }
                catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or ExternalException or IOException or NetworkInformationException or UnauthorizedAccessException)
                {
                    ShowSamplingError(exception);
                }
                finally { Interlocked.Exchange(ref _sampling, 0); }
            }));
        }
        catch (InvalidOperationException) when (IsDisposed || !IsHandleCreated)
        {
            Interlocked.Exchange(ref _sampling, 0);
        }
    }

    private void PostSamplingError(Exception exception)
    {
        if (IsDisposed || !IsHandleCreated)
        {
            Interlocked.Exchange(ref _sampling, 0);
            return;
        }
        try
        {
            BeginInvoke(new Action(() =>
            {
                try { ShowSamplingError(exception); }
                finally { Interlocked.Exchange(ref _sampling, 0); }
            }));
        }
        catch (InvalidOperationException) when (IsDisposed || !IsHandleCreated)
        {
            Interlocked.Exchange(ref _sampling, 0);
        }
    }

    private async Task DisposeProcessAfterSamplingAsync()
    {
        while (Volatile.Read(ref _sampling) != 0)
            await Task.Delay(25).ConfigureAwait(false);
        _process.Dispose();
    }

    private SystemInformationSample CaptureSample()
    {
        CpuProcessorSample[] processors = ReadProcessorSamples();
        _process.Refresh();
        TimeSpan processCpu = _process.TotalProcessorTime;
        var adapters = NetworkInterface.GetAllNetworkInterfaces()
            .Where(adapter => adapter.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .Select(adapter =>
            {
                IPv4InterfaceStatistics stats = adapter.GetIPv4Statistics();
                string addresses = string.Join(", ", adapter.GetIPProperties().UnicastAddresses.Select(address => address.Address.ToString()));
                return new NetworkAdapterCounters(adapter.Id, adapter.Name, adapter.OperationalStatus.ToString(),
                    stats.BytesReceived, stats.BytesSent, addresses);
            }).ToArray();
        if (!GetProcessIoCounters(_process.Handle, out ProcessIoCounters ioCounters))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not read application process I/O counters.");
        if (!TryGetMemoryStatus(out MemoryStatus memoryStatus))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not query system memory status.");
        ProcessSnapshot[] processes = ReadProcessSnapshots(out int inaccessibleProcessCount);
        GarbageCollectionSample garbageCollection = ReadGarbageCollectionSample();
        return new SystemInformationSample(DateTimeOffset.UtcNow, processors, processCpu, adapters, ioCounters,
            new ProcessMemoryCounters(_process.WorkingSet64, _process.PrivateMemorySize64,
                _process.VirtualMemorySize64, _process.PeakWorkingSet64), memoryStatus, processes,
            inaccessibleProcessCount, garbageCollection);
    }

    private void ApplySample(SystemInformationSample sample)
    {
        if (IsDisposed) return;
        double seconds = _previousSampleUtc == default ? 0 : (sample.CapturedUtc - _previousSampleUtc).TotalSeconds;
        if (seconds > 0)
        {
            double appCpu = Math.Clamp((sample.ProcessCpu - _previousProcessCpu).TotalSeconds / seconds /
                Math.Max(1, Environment.ProcessorCount) * 100, 0, 100);
            _applicationCpuChart.AddSample(appCpu);
            UpdateProcessorCharts(sample.Processors);
            UpdateNetwork(sample.Adapters, seconds);
            UpdateDisk(sample.IoCounters, seconds);
            UpdateMemory(sample.MemoryCounters, sample.SystemMemory);
            UpdateProcesses(sample.Processes, sample.InaccessibleProcessCount, seconds);
            UpdateGarbageCollection(sample.GarbageCollection, seconds);
        }
        else
        {
            UpdateNetwork(sample.Adapters, 0);
            UpdateDisk(sample.IoCounters, 0);
            UpdateMemory(sample.MemoryCounters, sample.SystemMemory);
            UpdateProcesses(sample.Processes, sample.InaccessibleProcessCount, 0);
            UpdateGarbageCollection(sample.GarbageCollection, 0);
        }
        _previousProcessors = sample.Processors;
        _previousProcessCpu = sample.ProcessCpu;
        _previousSampleUtc = sample.CapturedUtc;
        _lastSamplingError = null;
        _status.Text = $"Live · {Environment.ProcessorCount} logical processors · Process {Environment.ProcessId} · Updated {DateTimeOffset.Now:T}";
    }

    private void ShowSamplingError(Exception exception)
    {
        if (IsDisposed) return;
        _status.Text = $"Some performance counters could not be read: {exception.Message}";
        if (!string.Equals(_lastSamplingError, exception.Message, StringComparison.Ordinal))
            Log.Warning(exception, "Unable to sample one or more system-information counters");
        _lastSamplingError = exception.Message;
    }

    private void UpdateProcessorCharts(CpuProcessorSample[] current)
    {
        if (_previousProcessors is null || _previousProcessors.Length != current.Length) return;
        for (int index = 0; index < current.Length; index++)
        {
            string name = $"CPU {index + 1}";
            if (!_processorSeries.TryGetValue(name, out LiveChartControl? chart))
            {
                chart = new LiveChartControl(name, "System utilization (%)", 100, "System");
                _processorSeries.Add(name, chart);
                _processorCharts.Controls.Add(chart);
            }
            CpuProcessorSample old = _previousProcessors[index];
            CpuProcessorSample sample = current[index];
            long kernel = sample.KernelTime - old.KernelTime;
            long user = sample.UserTime - old.UserTime;
            long idle = sample.IdleTime - old.IdleTime;
            long total = kernel + user;
            double utilization = total <= 0 ? 0 : Math.Clamp((double)(total - idle) / total * 100, 0, 100);
            chart.AddSample(utilization);
        }
    }

    private void UpdateNetwork(NetworkAdapterCounters[] adapters, double elapsedSeconds)
    {
        (DataGridViewColumn? Column, ListSortDirection Direction) sort = CaptureSort(_networkGrid);
        string signature = string.Join('|', adapters.Select(adapter => adapter.Id).OrderBy(id => id, StringComparer.OrdinalIgnoreCase));
        if (!string.Equals(signature, _networkAdapterSignature, StringComparison.Ordinal))
        {
            _networkAdapterSignature = signature;
            _networkSamples.Clear();
            _networkGrid.Rows.Clear();
            foreach (Control chart in _networkCharts.Controls) chart.Dispose();
            _networkCharts.Controls.Clear();
            foreach (NetworkAdapterCounters adapter in adapters)
            {
                var chart = new LiveChartControl(adapter.Name, "Adapter traffic (bytes/sec)", null, "Received", "Sent");
                _networkSamples[adapter.Id] = new NetworkAdapterSample(adapter.Name, chart, 0, 0, false);
                _networkCharts.Controls.Add(chart);
            }
        }

        _networkGrid.Rows.Clear();
        foreach (NetworkAdapterCounters adapter in adapters)
        {
            if (!_networkSamples.TryGetValue(adapter.Id, out NetworkAdapterSample? previous)) continue;
            double receiveRate = previous.Initialized && elapsedSeconds > 0 ? Math.Max(0, adapter.BytesReceived - previous.BytesReceived) / elapsedSeconds : 0;
            double sendRate = previous.Initialized && elapsedSeconds > 0 ? Math.Max(0, adapter.BytesSent - previous.BytesSent) / elapsedSeconds : 0;
            previous.Chart.AddSample(receiveRate, sendRate);
            _networkSamples[adapter.Id] = previous with { BytesReceived = adapter.BytesReceived, BytesSent = adapter.BytesSent, Initialized = true };
            int rowIndex = _networkGrid.Rows.Add(adapter.Name, adapter.Status, FormatBytes(adapter.BytesReceived), FormatBytes(adapter.BytesSent),
                $"{FormatBytes((long)receiveRate)}/s", $"{FormatBytes((long)sendRate)}/s", adapter.Addresses);
            _networkGrid.Rows[rowIndex].DefaultCellStyle.BackColor = adapter.Status == OperationalStatus.Up.ToString()
                ? Color.Honeydew : Color.Gainsboro;
        }
        RestoreSort(_networkGrid, sort);
    }

    private void UpdateDisk(ProcessIoCounters counters, double elapsedSeconds)
    {
        (DataGridViewColumn? Column, ListSortDirection Direction) sort = CaptureSort(_diskGrid);
        long readBytes = checked((long)counters.ReadTransferCount);
        long writeBytes = checked((long)counters.WriteTransferCount);
        double readRate = _hasPreviousDiskSample && elapsedSeconds > 0 ? Math.Max(0, readBytes - _previousReadBytes) / elapsedSeconds : 0;
        double writeRate = _hasPreviousDiskSample && elapsedSeconds > 0 ? Math.Max(0, writeBytes - _previousWrittenBytes) / elapsedSeconds : 0;
        _diskChart.AddSample(readRate, writeRate);
        _diskGrid.Rows.Clear();
        _diskGrid.Rows.Add("Bytes read", FormatBytes(readBytes), $"{FormatBytes((long)readRate)}/s");
        _diskGrid.Rows.Add("Bytes written", FormatBytes(writeBytes), $"{FormatBytes((long)writeRate)}/s");
        _diskGrid.Rows.Add("Read operations", counters.ReadOperationCount.ToString("N0", CultureInfo.CurrentCulture), "Process lifetime total");
        _diskGrid.Rows.Add("Write operations", counters.WriteOperationCount.ToString("N0", CultureInfo.CurrentCulture), "Process lifetime total");
        RestoreSort(_diskGrid, sort);
        _previousReadBytes = readBytes;
        _previousWrittenBytes = writeBytes;
        _hasPreviousDiskSample = true;
    }

    private void UpdateMemory(ProcessMemoryCounters processMemory, MemoryStatus systemMemory)
    {
        _memoryChart.AddSample(processMemory.WorkingSet / (1024d * 1024d), processMemory.PrivateBytes / (1024d * 1024d));
        if (_tabs.TabPages[4].Controls.OfType<TableLayoutPanel>().FirstOrDefault() is { } layout &&
            layout.Controls.OfType<TableLayoutPanel>().FirstOrDefault() is { } table && table.RowCount >= 9)
        {
            table.GetControlFromPosition(1, 0)!.Text = FormatBytes(processMemory.WorkingSet);
            table.GetControlFromPosition(1, 1)!.Text = FormatBytes(processMemory.PrivateBytes);
            table.GetControlFromPosition(1, 2)!.Text = FormatBytes(processMemory.VirtualBytes);
            table.GetControlFromPosition(1, 3)!.Text = FormatBytes(processMemory.PeakWorkingSet);
            table.GetControlFromPosition(1, 5)!.Text = FormatBytes(systemMemory.AvailablePhysical);
            table.GetControlFromPosition(1, 6)!.Text = $"{systemMemory.MemoryLoad}%";
            table.GetControlFromPosition(1, 7)!.Text = FormatBytes(systemMemory.TotalPageFile);
            table.GetControlFromPosition(1, 8)!.Text = FormatBytes(systemMemory.AvailablePageFile);
        }
    }

    private void UpdateProcesses(ProcessSnapshot[] processes, int inaccessibleCount, double elapsedSeconds)
    {
        (DataGridViewColumn? Column, ListSortDirection Direction) sort = CaptureSort(_processGrid);
        _processGrid.Rows.Clear();
        long processCpuTicks = 0;
        var currentCpuTimes = new Dictionary<int, TimeSpan>();
        foreach (ProcessSnapshot process in processes.OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            currentCpuTimes[process.Id] = process.CpuTime;
            double cpuPercent = 0;
            if (elapsedSeconds > 0 && _previousProcessCpuTimes.TryGetValue(process.Id, out TimeSpan previousCpu))
            {
                TimeSpan difference = process.CpuTime - previousCpu;
                if (difference > TimeSpan.Zero)
                    cpuPercent = Math.Clamp(difference.TotalSeconds / elapsedSeconds / Math.Max(1, Environment.ProcessorCount) * 100, 0, 100);
            }
            processCpuTicks += (long)(cpuPercent * 1000);
            int rowIndex = _processGrid.Rows.Add(process.Name, process.Id, cpuPercent, process.WorkingSet,
                process.ThreadCount, process.Priority, "Running");
            _processGrid.Rows[rowIndex].DefaultCellStyle.BackColor = cpuPercent >= 50
                ? Color.MistyRose : cpuPercent >= 10 ? Color.LemonChiffon : Color.Honeydew;
        }
        _previousProcessCpuTimes.Clear();
        foreach ((int id, TimeSpan cpuTime) in currentCpuTimes) _previousProcessCpuTimes[id] = cpuTime;
        _processCpuChart.AddSample(Math.Clamp(processCpuTicks / 1000d, 0, 100));
        _processStatus.Text = $"{processes.Length:N0} running process(es); {inaccessibleCount:N0} unavailable due to access restrictions or process exit. CPU is system-wide per process.";
        RestoreSort(_processGrid, sort);
    }

    private void UpdateGarbageCollection(GarbageCollectionSample sample, double elapsedSeconds)
    {
        double allocationRate = _hasPreviousGarbageCollectionSample && elapsedSeconds > 0
            ? Math.Max(0, sample.TotalAllocatedBytes - _previousAllocatedBytes) / elapsedSeconds
            : 0;
        _managedHeapChart.AddSample(sample.HeapSizeBytes / (1024d * 1024d), sample.FragmentedBytes / (1024d * 1024d));
        _allocationRateChart.AddSample(allocationRate / (1024d * 1024d));
        _previousAllocatedBytes = sample.TotalAllocatedBytes;
        _hasPreviousGarbageCollectionSample = true;
        _garbageCollectionGrid.Rows.Clear();
        _garbageCollectionGrid.Rows.Add("Managed heap size", FormatBytes(sample.HeapSizeBytes), "Application process");
        _garbageCollectionGrid.Rows.Add("Fragmented bytes", FormatBytes(sample.FragmentedBytes), "Application process");
        _garbageCollectionGrid.Rows.Add("Allocated bytes", FormatBytes(sample.TotalAllocatedBytes), "Application process lifetime");
        _garbageCollectionGrid.Rows.Add("Allocation rate", $"{FormatBytes((long)allocationRate)}/s", "Application process");
        _garbageCollectionGrid.Rows.Add("Gen 0 / 1 / 2 collections", $"{sample.Gen0Collections:N0} / {sample.Gen1Collections:N0} / {sample.Gen2Collections:N0}", "Application process lifetime");
        _garbageCollectionGrid.Rows.Add("GC latency mode", sample.LatencyMode, "Application process");
        _garbageCollectionGrid.Rows.Add("Server GC", sample.IsServerGc ? "Enabled" : "Disabled", "Application process");
        _garbageCollectionGrid.Rows.Add("System memory load", FormatBytes(sample.MemoryLoadBytes), "Whole system");
        _garbageCollectionGrid.Rows.Add("Available GC memory", FormatBytes(sample.TotalAvailableMemoryBytes), "Whole system limit");
    }

    private static ProcessSnapshot[] ReadProcessSnapshots(out int inaccessibleCount)
    {
        inaccessibleCount = 0;
        Process[] processes = Process.GetProcesses();
        var snapshots = new List<ProcessSnapshot>(processes.Length);
        foreach (Process process in processes)
        {
            using (process)
            {
                try
                {
                    process.Refresh();
                    snapshots.Add(new ProcessSnapshot(process.Id, process.ProcessName, process.TotalProcessorTime,
                        process.WorkingSet64, process.Threads.Count, process.PriorityClass.ToString()));
                }
                catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
                {
                    inaccessibleCount++;
                }
            }
        }
        return snapshots.ToArray();
    }

    private static GarbageCollectionSample ReadGarbageCollectionSample()
    {
        GCMemoryInfo memoryInfo = GC.GetGCMemoryInfo();
        return new GarbageCollectionSample(GC.GetTotalAllocatedBytes(precise: false), memoryInfo.HeapSizeBytes,
            memoryInfo.FragmentedBytes, memoryInfo.MemoryLoadBytes, memoryInfo.TotalAvailableMemoryBytes,
            GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2), GCSettings.LatencyMode.ToString(), GCSettings.IsServerGC);
    }

    private static CpuProcessorSample[] ReadProcessorSamples()
    {
        uint activeProcessorCount = GetActiveProcessorCount(ushort.MaxValue);
        if (activeProcessorCount == 0)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not report the active logical-processor count.");
        int structureSize = Marshal.SizeOf<CpuProcessorSample>();
        int capacity = checked((int)Math.Max(activeProcessorCount, (uint)Environment.ProcessorCount));
        IntPtr buffer = Marshal.AllocHGlobal(checked(structureSize * capacity));
        try
        {
            int status = NtQuerySystemInformation(8, buffer, checked((uint)(structureSize * capacity)), out uint returnedLength);
            if (status < 0)
                throw new Win32Exception(status, "Windows could not return per-processor performance counters.");
            int available = checked((int)returnedLength) / structureSize;
            if (available == 0)
                throw new InvalidOperationException("Windows returned no per-processor performance counters.");
            var results = new CpuProcessorSample[available];
            for (int index = 0; index < results.Length; index++)
                results[index] = Marshal.PtrToStructure<CpuProcessorSample>(IntPtr.Add(buffer, index * structureSize));
            return results;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static ulong GetInstalledMemoryBytes()
    {
        if (!TryGetMemoryStatus(out MemoryStatus status))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not query installed physical memory.");
        return status.TotalPhysical;
    }

    private static bool TryGetMemoryStatus(out MemoryStatus status)
    {
        status = new MemoryStatus { Length = checked((uint)Marshal.SizeOf<MemoryStatus>()) };
        return GlobalMemoryStatusEx(ref status);
    }

    private static string? ReadRegistryString(RegistryKey root, string subKey, string valueName)
    {
        try { return root.OpenSubKey(subKey, writable: false)?.GetValue(valueName) as string; }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            Log.Warning(exception, "Unable to read system-information registry value {RegistryValue}", valueName);
            return null;
        }
    }

    private static TableLayoutPanel CreateInformationTable() => new()
    {
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        ColumnCount = 2,
        Dock = DockStyle.Top,
        Padding = new Padding(18),
        ColumnStyles = { new ColumnStyle(SizeType.Absolute, 240), new ColumnStyle(SizeType.Percent, 100) }
    };

    private static void AddInfo(TableLayoutPanel table, string label, string value)
    {
        int row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(new Label { Text = label, AutoSize = true, Font = new Font(SystemFonts.DefaultFont, FontStyle.Bold), Padding = new Padding(4, 8, 8, 8) }, 0, row);
        table.Controls.Add(new Label { Text = value, AutoSize = true, MaximumSize = new Size(1000, 0), Padding = new Padding(4, 8, 8, 8) }, 1, row);
    }

    private static Control WrapInScrollPanel(Control child)
    {
        var panel = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        panel.Controls.Add(child);
        return panel;
    }

    private static DataGridView CreateGrid() => new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
        BackgroundColor = SystemColors.Window,
        RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        MultiSelect = false
    };

    private static DataGridViewTextBoxColumn CreateTextColumn(string title, int width) => new()
    {
        HeaderText = title,
        Name = title,
        Width = width,
        SortMode = DataGridViewColumnSortMode.Automatic
    };

    private static (DataGridViewColumn? Column, ListSortDirection Direction) CaptureSort(DataGridView grid) =>
        (grid.SortedColumn, grid.SortOrder == SortOrder.Descending ? ListSortDirection.Descending : ListSortDirection.Ascending);

    private static void RestoreSort(DataGridView grid, (DataGridViewColumn? Column, ListSortDirection Direction) sort)
    {
        if (sort.Column is not null && grid.Columns.Contains(sort.Column.Name) && grid.Columns[sort.Column.Name] is { } column)
            grid.Sort(column, sort.Direction);
    }

    private static FlowLayoutPanel CreateFlowPanel() => new()
    {
        FlowDirection = FlowDirection.LeftToRight,
        WrapContents = true,
        AutoScroll = true,
        Padding = new Padding(8)
    };

    private static string JoinValues(string? first, string? second) => string.Join(" / ", new[] { first, second }.Where(value => !string.IsNullOrWhiteSpace(value)));

    private static string FormatBytes(long bytes) => FormatBytes((ulong)Math.Max(0, bytes));

    private static string FormatBytes(ulong bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB", "PB"];
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
        return $"{value:N1} {units[unit]}";
    }

    private string SafeProcessStartTime()
    {
        try { return _process.StartTime.ToString("F", CultureInfo.CurrentCulture); }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException)
        { Log.Warning(exception, "Unable to read application process start time"); return "Unavailable"; }
    }

    private string SafeProcessPriority()
    {
        try { return _process.PriorityClass.ToString(); }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException)
        { Log.Warning(exception, "Unable to read application process priority"); return "Unavailable"; }
    }

    private string SafeProcessThreadCount()
    {
        try { return _process.Threads.Count.ToString(CultureInfo.CurrentCulture); }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        { Log.Warning(exception, "Unable to read application thread count"); return "Unavailable"; }
    }

    private string SafeProcessHandleCount()
    {
        try { return _process.HandleCount.ToString(CultureInfo.CurrentCulture); }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        { Log.Warning(exception, "Unable to read application handle count"); return "Unavailable"; }
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int systemInformationClass, IntPtr systemInformation,
        uint systemInformationLength, out uint returnLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint GetActiveProcessorCount(ushort groupNumber);

    [DllImport("kernel32.dll", EntryPoint = "GlobalMemoryStatusEx", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus buffer);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessIoCounters(IntPtr processHandle, out ProcessIoCounters ioCounters);

    [StructLayout(LayoutKind.Sequential)]
    private struct CpuProcessorSample
    {
        public long IdleTime;
        public long KernelTime;
        public long UserTime;
        public long DpcTime;
        public long InterruptTime;
        public uint InterruptCount;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MemoryStatus
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhysical;
        public ulong AvailablePhysical;
        public ulong TotalPageFile;
        public ulong AvailablePageFile;
        public ulong TotalVirtual;
        public ulong AvailableVirtual;
        public ulong AvailableExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessIoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    private sealed record NetworkAdapterSample(string Name, LiveChartControl Chart, long BytesReceived, long BytesSent, bool Initialized);
    private sealed record NetworkAdapterCounters(string Id, string Name, string Status, long BytesReceived, long BytesSent, string Addresses);
    private sealed record ProcessMemoryCounters(long WorkingSet, long PrivateBytes, long VirtualBytes, long PeakWorkingSet);
    private sealed record ProcessSnapshot(int Id, string Name, TimeSpan CpuTime, long WorkingSet, int ThreadCount, string Priority);
    private sealed record GarbageCollectionSample(long TotalAllocatedBytes, long HeapSizeBytes, long FragmentedBytes,
        long MemoryLoadBytes, long TotalAvailableMemoryBytes, int Gen0Collections, int Gen1Collections,
        int Gen2Collections, string LatencyMode, bool IsServerGc);
    private sealed record SystemInformationSample(DateTimeOffset CapturedUtc, CpuProcessorSample[] Processors,
        TimeSpan ProcessCpu, NetworkAdapterCounters[] Adapters, ProcessIoCounters IoCounters,
        ProcessMemoryCounters MemoryCounters, MemoryStatus SystemMemory, ProcessSnapshot[] Processes,
        int InaccessibleProcessCount, GarbageCollectionSample GarbageCollection);
    private sealed record StorageVolumeInfo(string Name, string Label, string Format, string Type,
        string TotalSize, string Used, string Available, double UsedPercent, bool Ready);
}

internal sealed class LiveChartControl : Control
{
    private static readonly Color[] ChartSeriesColors = [Color.FromArgb(38, 139, 210), Color.FromArgb(220, 80, 65), Color.FromArgb(46, 160, 100), Color.FromArgb(174, 113, 204)];
    private readonly string[] _seriesNames;
    private readonly Queue<double[]> _samples = new();
    private readonly double? _maximum;
    private readonly PanZoomViewport _viewport = new();

    public LiveChartControl(string title, string unit, double? maximum, params string[] seriesNames)
    {
        Title = title;
        Unit = unit;
        _maximum = maximum;
        _seriesNames = seriesNames;
        DoubleBuffered = true;
        BackColor = SystemColors.Window;
        ForeColor = SystemColors.ControlText;
        MinimumSize = new Size(260, 190);
        Size = new Size(390, 230);
        AccessibleName = $"{title}; mouse wheel zooms; drag pans; double-click resets";
        _viewport.Attach(this, Invalidate);
        Disposed += (_, _) => _viewport.Dispose();
    }

    private string Title { get; }
    private string Unit { get; }

    public void AddSample(params double[] values)
    {
        if (IsDisposed || values.Length != _seriesNames.Length) return;
        _samples.Enqueue(values);
        while (_samples.Count > 60) _samples.Dequeue();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(BackColor);
        using var border = new Pen(SystemColors.ControlDark);
        graphics.DrawRectangle(border, 0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
        using var titleFont = new Font(Font, FontStyle.Bold);
        TextRenderer.DrawText(graphics, Title, titleFont, new Rectangle(10, 7, Width - 20, 22), ForeColor);
        Rectangle plot = new(42, 38, Math.Max(1, Width - 55), Math.Max(1, Height - 76));
        RectangleF view = _viewport.Transform(plot);
        GraphicsState saved = graphics.Save();
        graphics.SetClip(plot);
        using var gridPen = new Pen(Color.FromArgb(225, 228, 232));
        for (int step = 0; step <= 4; step++)
        {
            float y = view.Top + view.Height * step / 4;
            graphics.DrawLine(gridPen, view.Left, y, view.Right, y);
        }
        double maxValue = _maximum ?? Math.Max(1, _samples.SelectMany(sample => sample).DefaultIfEmpty(1).Max() * 1.15);
        for (int series = 0; series < _seriesNames.Length; series++)
        {
            PointF? previous = null;
            int sampleIndex = 0;
            foreach (double[] sample in _samples)
            {
                float x = _samples.Count <= 1 ? view.Right : view.Left + (float)sampleIndex / (_samples.Count - 1) * view.Width;
                float y = view.Bottom - (float)Math.Clamp(sample[series] / maxValue, 0, 1) * view.Height;
                var current = new PointF(x, y);
                if (previous is PointF point)
                {
                    using var line = new Pen(ChartSeriesColors[series % ChartSeriesColors.Length], 2);
                    graphics.DrawLine(line, point, current);
                }
                previous = current;
                sampleIndex++;
            }
        }
        graphics.Restore(saved);
        TextRenderer.DrawText(graphics, $"{maxValue:N0}", Font, new Point(3, plot.Top - 7), SystemColors.GrayText);
        TextRenderer.DrawText(graphics, Unit, Font, new Rectangle(42, Height - 34, Width - 55, 18), SystemColors.GrayText);
        TextRenderer.DrawText(graphics, "Wheel: zoom · Drag: pan · Double-click: reset", Font,
            new Rectangle(Width - 210, 4, 205, 18), SystemColors.GrayText, TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
        int legendX = 12;
        int legendY = Height - 18;
        for (int index = 0; index < _seriesNames.Length; index++)
        {
            using var brush = new SolidBrush(ChartSeriesColors[index % ChartSeriesColors.Length]);
            graphics.FillRectangle(brush, legendX, legendY + 2, 9, 9);
            TextRenderer.DrawText(graphics, _seriesNames[index], Font, new Point(legendX + 13, legendY - 2), ForeColor);
            legendX += 18 + TextRenderer.MeasureText(_seriesNames[index], Font).Width;
        }
    }
}
