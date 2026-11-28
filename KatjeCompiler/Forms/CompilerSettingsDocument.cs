namespace KatjeCompiler.Forms;

public sealed class CompilerSettingsDocument : Form
{
    private readonly BasicCompilerSettingsService _settings;
    private readonly AiTaskQueueService _tasks;
    private readonly Action<Exception, string> _report;
    private readonly WslDistributionService _wsl = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly TextBox _projectRoot = new() { Dock = DockStyle.Top, PlaceholderText = NativeLibraryDefaults.DefaultProjectRoot };
    private readonly ComboBox _wslDistribution = new() { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox _wslCompilerPath = new() { Dock = DockStyle.Top, PlaceholderText = "clang" };
    private readonly ComboBox _defaultTargetPlatform = new() { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox _compilerPath = new() { Dock = DockStyle.Top, PlaceholderText = "Leave blank to discover Clang or Visual Studio C compiler" };
    private readonly TextBox _targetTriple = new() { Dock = DockStyle.Top, PlaceholderText = "e.g. x86_64-unknown-linux-gnu (blank uses host)" };
    private readonly TextBox _sysroot = new() { Dock = DockStyle.Top, PlaceholderText = "Optional target SDK / sysroot directory" };
    private readonly TextBox _sdlInclude = new() { Dock = DockStyle.Top, PlaceholderText = "Optional SDL2 include directory" };
    private readonly TextBox _sdlLibrary = new() { Dock = DockStyle.Top, PlaceholderText = "Optional SDL2 library directory" };
    private readonly ToolStripStatusLabel _status = new("Ready") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };

    public CompilerSettingsDocument(BasicCompilerSettingsService settings, AiTaskQueueService tasks, Action<Exception, string> report)
    {
        _settings = settings;
        _tasks = tasks;
        _report = report;
        _defaultTargetPlatform.Items.AddRange(["Windows", "Linux"]);
        _defaultTargetPlatform.SelectedItem = "Windows";
        Text = "Compiler & Language Settings";
        Width = 900;
        Height = 620;
        MinimumSize = new Size(680, 460);
        var pages = new TabControl { Dock = DockStyle.Fill };
        pages.TabPages.Add(CreatePage("Compiler", [
            ("Compiler executable", _compilerPath),
            ("Target triple (optional)", _targetTriple),
            ("Target sysroot (optional)", _sysroot)
        ], "Leave the executable blank to discover Clang on PATH or in a standard LLVM install, including C:\\Program Files\\LLVM\\bin\\clang.exe. Windows linking uses the installed Visual Studio C++ toolchain and Windows SDK. If Clang is unavailable, KatjeCompiler can use the Visual Studio C compiler for Windows-native, non-SDL2 programs. Specify a target triple and its matching sysroot to cross-compile with Clang."));
        pages.TabPages.Add(CreatePage("SDL2 libraries", [
            ("SDL2 include directory", _sdlInclude),
            ("SDL2 library directory", _sdlLibrary)
        ], "The LLVM installation does not include SDL2. KatjeCompiler detects a Windows SDL2 SDK under Libraries when available; otherwise, these directories must point to an SDK built for the selected target. The include directory must contain SDL2\\SDL.h and the library directory must contain the SDL2 link library. Blank values use SDL2_INCLUDE_DIR and SDL2_LIB_DIR environment variables. Windows SDL2 programs (graphics or audio) copy SDL2.dll beside the executable."));
        pages.TabPages.Add(CreateProjectPage());
        pages.TabPages.Add(CreateAboutPage());

        var save = new Button { Text = "Save Settings", AutoSize = true };
        save.Click += async (_, _) => await SaveSettingsAsync();
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new Padding(8) };
        buttons.Controls.Add(save);
        var status = new StatusStrip();
        status.Items.Add(_status);
        Controls.Add(pages);
        Controls.Add(status);
        Controls.Add(buttons);
        Shown += async (_, _) => await LoadSettingsAsync();
        FormClosing += (_, _) => _lifetime.Cancel();
        FormClosed += (_, _) => _lifetime.Dispose();
    }

    private TabPage CreatePage(string title, IReadOnlyList<(string Label, TextBox Input)> fields, string helpText)
    {
        var page = new TabPage(title);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = fields.Count * 2 + 1, AutoScroll = true };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach ((string label, TextBox input) in fields)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(3, 10, 3, 4) });
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(input);
        }
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = helpText, AutoSize = true, MaximumSize = new Size(800, 0), Margin = new Padding(3, 16, 3, 3) });
        page.Controls.Add(layout);
        return page;
    }

    private TabPage CreateProjectPage()
    {
        var page = new TabPage("Project & WSL");
        var layout = new TableLayoutPanel { Dock = DockStyle.Top, Padding = new Padding(16), ColumnCount = 1, RowCount = 10, AutoSize = true };
        layout.Controls.Add(new Label { Text = "Default platform for new projects", AutoSize = true, Margin = new Padding(3, 10, 3, 4) });
        layout.Controls.Add(_defaultTargetPlatform);
        layout.Controls.Add(new Label { Text = "Project workspace root", AutoSize = true, Margin = new Padding(3, 10, 3, 4) });
        layout.Controls.Add(_projectRoot);
        layout.Controls.Add(new Label { Text = "WSL distribution for Linux builds and programs", AutoSize = true, Margin = new Padding(3, 16, 3, 4) });
        layout.Controls.Add(_wslDistribution);
        layout.Controls.Add(new Label { Text = "Compiler command inside the distribution", AutoSize = true, Margin = new Padding(3, 12, 3, 4) });
        layout.Controls.Add(_wslCompilerPath);
        var refresh = new Button { Text = "Refresh WSL distributions", AutoSize = true };
        refresh.Click += async (_, _) => await RefreshWslDistributionsAsync(_wslDistribution.SelectedItem as string);
        layout.Controls.Add(refresh);
        layout.Controls.Add(new Label
        {
            AutoSize = true,
            MaximumSize = new Size(800, 0),
            Margin = new Padding(3, 16, 3, 3),
            Text = "This platform is the default for new projects; each project can still choose Windows or Linux separately in its Target control. For Linux projects, select an installed WSL distribution here and install clang inside it (for example: sudo apt install clang). Projects use <root>\\<language>\\<name>\\src, obj, bin, and backups folders."
        });
        page.Controls.Add(layout);
        return page;
    }

    private static TabPage CreateAboutPage()
    {
        var page = new TabPage("Cross-compiling");
        page.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20),
            Text = "Clang can generate code for many architectures and operating systems, but a compiler alone is not a complete cross-platform SDK. Install the target's headers, linker, C runtime, system libraries, and (for SDL2 graphics or audio) SDL2 libraries; then configure the target triple and sysroot above. Generated programs run on the operating system and CPU they were built for. WSL builds use the selected Linux distribution and its installed toolchain."
        });
        return page;
    }

    private async Task RefreshWslDistributionsAsync(string? selectedDistribution)
    {
        try
        {
            IReadOnlyList<string> distributions = await _tasks.Enqueue("List WSL distributions",
                context => _wsl.ListAsync(context.CancellationToken), _lifetime.Token);
            _wslDistribution.Items.Clear();
            _wslDistribution.Items.Add(string.Empty);
            foreach (string distribution in distributions) _wslDistribution.Items.Add(distribution);
            _wslDistribution.SelectedItem = distributions.FirstOrDefault(name => name.Equals(selectedDistribution, StringComparison.OrdinalIgnoreCase)) ?? string.Empty;
            _status.Text = distributions.Count == 0 ? "No WSL distributions found." : $"Found {distributions.Count} WSL distributions.";
        }
        catch (OperationCanceledException) { }
        catch (Exception exception)
        {
            _status.Text = "Could not list WSL distributions.";
            _report(exception, "List Windows Subsystem for Linux distributions");
        }
    }

    private async Task LoadSettingsAsync()
    {
        try
        {
            BasicCompilerSettings settings = await _tasks.Enqueue("Load KatjeCompiler compiler settings",
                context => _settings.LoadAsync(context.CancellationToken), _lifetime.Token);
            _compilerPath.Text = settings.CompilerPath;
            _targetTriple.Text = settings.TargetTriple;
            _sysroot.Text = settings.Sysroot;
            _sdlInclude.Text = settings.Sdl2IncludeDirectory;
            _sdlLibrary.Text = settings.Sdl2LibraryDirectory;
            _projectRoot.Text = settings.ProjectRoot;
            _defaultTargetPlatform.SelectedItem = settings.DefaultTargetPlatform is "Linux" ? "Linux" : "Windows";
            _wslCompilerPath.Text = string.IsNullOrWhiteSpace(settings.WslCompilerPath) ? "clang" : settings.WslCompilerPath;
            await RefreshWslDistributionsAsync(settings.WslDistribution);
            _status.Text = "Compiler and project settings loaded.";
        }
        catch (OperationCanceledException) { }
        catch (Exception exception)
        {
            _status.Text = "Could not load compiler settings.";
            _report(exception, "Load KatjeCompiler compiler settings");
        }
    }

    private async Task SaveSettingsAsync()
    {
        var settings = new BasicCompilerSettings(
            _compilerPath.Text.Trim(), _targetTriple.Text.Trim(), _sysroot.Text.Trim(),
            _sdlInclude.Text.Trim(), _sdlLibrary.Text.Trim(), _projectRoot.Text.Trim(),
            _wslDistribution.SelectedItem as string ?? string.Empty,
            string.IsNullOrWhiteSpace(_wslCompilerPath.Text) ? "clang" : _wslCompilerPath.Text.Trim(),
            _defaultTargetPlatform.SelectedItem as string ?? "Windows");
        try
        {
            _status.Text = "Saving compiler settings...";
            await _tasks.Enqueue("Save KatjeCompiler compiler settings",
                async context =>
                {
                    await _settings.SaveAsync(settings, context.CancellationToken).ConfigureAwait(false);
                    return true;
                }, _lifetime.Token);
            _status.Text = "Settings saved. Compile tasks and new projects will use the configured options.";
        }
        catch (OperationCanceledException) { _status.Text = "Save cancelled."; }
        catch (Exception exception)
        {
            _status.Text = "Could not save compiler settings.";
            _report(exception, "Save KatjeCompiler compiler settings");
        }
    }
}
