namespace KatjeCompiler.Forms;

using KatjeCompiler.Documents;

public sealed class MdiMainForm : Form
{
    private readonly AiProviderVaultService _providerVault;
    private readonly AiModelCatalogService _catalog;
    private readonly AiTaskQueueService _aiTasks;
    private readonly BrowserSessionService _webBrowser;
    private readonly ApplicationLogBuffer _logs;
    private readonly WindowLayoutService _layout;
    private readonly BasicCompilerSettingsService _compilerSettings;
    private readonly BasicProjectExamplesService _projectExamples;
    private readonly ArduinoBoardListCache _arduinoBoardCache = new();
    private readonly BrowserNetworkServerSettingsService _networkServerSettings;
    private readonly HashSet<string> _activeProjectRuns = new(StringComparer.OrdinalIgnoreCase);
    private readonly BrowserGarbageFileSettingsService _garbageFileSettings;
    private readonly BrowserAiAnalysisService _browserAiAnalysis;
    private readonly string _dataDirectory = Program.GetApplicationDataDirectory(Environment.SpecialFolder.LocalApplicationData);
    private readonly string _settingsDirectory = Program.GetApplicationDataDirectory(Environment.SpecialFolder.ApplicationData);
    private ToolStripMenuItem? _saveBasicMenuItem;
    private ToolStripMenuItem? _saveBasicAsMenuItem;
    private ToolStripMenuItem? _basicMenu;
    private ToolStripMenuItem? _arduinoCompileMenuItem;
    private ToolStripMenuItem? _arduinoGenerateMenuItem;
    private ToolStripMenuItem? _arduinoUploadMenuItem;
    private ToolStripMenuItem? _arduinoProjectActionsMenu;
    private ToolStripButton? _saveBasicToolbarButton;
    private ToolStripButton? _aiTasksToolbarButton;
    private ToolStripButton? _compileToolbarButton;
    private ToolStripButton? _transpileToolbarButton;
    private ToolStrip? _mainToolbar;
    private StatusStrip? _mainStatusStrip;
    private readonly ToolStripStatusLabel _status = new("Ready") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly System.Windows.Forms.Timer _statusTimer = new() { Interval = 30_000 };
    private bool _restoringOpenProjects;
    private bool _closingAfterOpenProjectsSave;

    public MdiMainForm(AiProviderVaultService providerVault, AiModelCatalogService catalog, AiTaskQueueService aiTasks,
        BrowserSessionService webBrowser, ApplicationLogBuffer logs, WindowLayoutService layout)
    {
        _providerVault = providerVault;
        _catalog = catalog;
        _aiTasks = aiTasks;
        _webBrowser = webBrowser;
        _logs = logs;
        _layout = layout;
        _compilerSettings = new BasicCompilerSettingsService(_settingsDirectory);
        _projectExamples = new BasicProjectExamplesService(_settingsDirectory, _dataDirectory);
        _projectExamples.EnsureLanguageFolders();
        _networkServerSettings = new BrowserNetworkServerSettingsService(_settingsDirectory);
        _garbageFileSettings = new BrowserGarbageFileSettingsService(_settingsDirectory);
        _browserAiAnalysis = new BrowserAiAnalysisService(providerVault, catalog, aiTasks);
        Text = "KatjeCompiler Studio — Knowledge And Technology Joyfully Engaged (Katje)";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
        IsMdiContainer = true;
        Width = 1400;
        Height = 900;
        StartPosition = FormStartPosition.CenterScreen;
        MenuStrip menu = BuildMenu();
        MainMenuStrip = menu;
        ToolStrip toolbar = BuildToolbar();
        _mainToolbar = toolbar;
        var status = new StatusStrip();
        _mainStatusStrip = status;
        status.Items.AddRange([_status, new ToolStripStatusLabel($"© {DateTime.Now.Year} Katje")]);
        Controls.Add(toolbar);
        Controls.Add(menu);
        Controls.Add(status);
        _statusTimer.Tick += (_, _) => { _statusTimer.Stop(); _status.Text = "Ready"; };
        _aiTasks.Updated += UpdateAiTasksToolbarButton;
        UpdateAiTasksToolbarButton(this, EventArgs.Empty);
        Shown += async (_, _) =>
        {
            RestoreMainPlacement();
            UpdateAiTasksToolbarButton(this, EventArgs.Empty);
            await RestoreOpenProjectsAsync();
            if (Environment.GetCommandLineArgs().Length > 1) OpenPath(Environment.GetCommandLineArgs()[1]);
        };
        FormClosing += async (_, args) =>
        {
            SaveMainPlacement();
            if (_closingAfterOpenProjectsSave) return;
            args.Cancel = true;
            _closingAfterOpenProjectsSave = true;
            await PersistOpenProjectsAsync();
            if (!IsDisposed) Close();
        };
        FormClosed += (_, _) =>
        {
            _aiTasks.Updated -= UpdateAiTasksToolbarButton;
            _statusTimer.Stop();
            _statusTimer.Dispose();
        };
        MdiChildActivate += (_, _) =>
        {
            if (ActiveMdiChild is { } child)
            {
                child.Icon = Icon;
                WinFormsDocumentStyler.Apply(child);
            }
            bool hasSourceDocument = ActiveMdiChild is KatjeCompilerDocument or SourceCodeDocument or ArduinoProjectDocument;
            bool canSaveAs = ActiveMdiChild is KatjeCompilerDocument or SourceCodeDocument;
            if (_saveBasicMenuItem is not null) _saveBasicMenuItem.Enabled = hasSourceDocument;
            if (_saveBasicAsMenuItem is not null) _saveBasicAsMenuItem.Enabled = canSaveAs;
            if (_saveBasicToolbarButton is not null) _saveBasicToolbarButton.Enabled = hasSourceDocument;
            if (_compileToolbarButton is not null) _compileToolbarButton.Enabled = hasSourceDocument;
            if (_transpileToolbarButton is not null) _transpileToolbarButton.Enabled = canSaveAs;
            if (_basicMenu is not null) _basicMenu.Enabled = ActiveMdiChild is KatjeCompilerDocument;
            bool hasArduinoProject = ActiveMdiChild is ArduinoProjectDocument;
            if (_arduinoCompileMenuItem is not null) _arduinoCompileMenuItem.Enabled = hasArduinoProject;
            if (_arduinoGenerateMenuItem is not null) _arduinoGenerateMenuItem.Enabled = hasArduinoProject;
            if (_arduinoUploadMenuItem is not null) _arduinoUploadMenuItem.Enabled = hasArduinoProject;
            if (_arduinoProjectActionsMenu is not null) _arduinoProjectActionsMenu.Enabled = hasArduinoProject;
        };
    }

    private MenuStrip BuildMenu()
    {
        var file = new ToolStripMenuItem("&File");
        file.DropDownItems.Add(CreateMenu("New Programming Project...", (_, _) => OpenProjectCreator(), Keys.Control | Keys.N));
        file.DropDownItems.Add(CreateMenu("New Arduino Board Project...", (_, _) => OpenArduinoProjectCreator()));
        file.DropDownItems.Add(CreateMenu("Open Arduino Board Project...", (_, _) => OpenArduinoProjectPicker()));
        file.DropDownItems.Add(CreateMenu("Open Existing Project...", (_, _) => OpenProjectCreator(showExistingProjects: true), Keys.Control | Keys.O));
        file.DropDownItems.Add(CreateMenu("Open Source Program...", (_, _) => OpenKatjeCompilerPicker(), Keys.Control | Keys.Shift | Keys.O));
        _saveBasicMenuItem = CreateMenu("Save Source", (_, _) => SaveActiveSource(), Keys.Control | Keys.S);
        _saveBasicMenuItem.Enabled = false;
        file.DropDownItems.Add(_saveBasicMenuItem);
        _saveBasicAsMenuItem = CreateMenu("Save Source As...", (_, _) => SaveActiveSourceAs(), Keys.Control | Keys.Shift | Keys.S);
        _saveBasicAsMenuItem.Enabled = false;
        file.DropDownItems.Add(_saveBasicAsMenuItem);
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(CreateMenu("Close Document", (_, _) => ActiveMdiChild?.Close()));
        file.DropDownItems.Add(CreateMenu("Exit", (_, _) => Close(), Keys.Alt | Keys.F4));
        var edit = new ToolStripMenuItem("&Edit");
        edit.DropDownItems.Add(CreateMenu("Select All", (_, _) =>
        {
            if (ActiveMdiChild?.ActiveControl is TextBoxBase textBox) textBox.SelectAll();
            else if (ActiveMdiChild?.ActiveControl is DataGridView grid) grid.SelectAll();
        }));
        var view = new ToolStripMenuItem("&View");
        var toolbarVisibility = new ToolStripMenuItem("Toolbar") { CheckOnClick = true, Checked = true };
        toolbarVisibility.CheckedChanged += (_, _) => { if (_mainToolbar is not null) _mainToolbar.Visible = toolbarVisibility.Checked; };
        var statusVisibility = new ToolStripMenuItem("Status Bar") { CheckOnClick = true, Checked = true };
        statusVisibility.CheckedChanged += (_, _) => { if (_mainStatusStrip is not null) _mainStatusStrip.Visible = statusVisibility.Checked; };
        view.DropDownItems.Add(toolbarVisibility);
        view.DropDownItems.Add(statusVisibility);
        view.DropDownItems.Add(new ToolStripSeparator());
        view.DropDownItems.Add(CreateMenu("Refresh active document", (_, _) => RefreshActiveDocument()));
        var tools = new ToolStripMenuItem("&Tools");
        tools.DropDownItems.Add(CreateMenu("Background Tasks", (_, _) => OpenTaskManager()));
        tools.DropDownItems.Add(new ToolStripSeparator());
        tools.DropDownItems.Add(CreateMenu("AI Providers & Models", (_, _) => OpenProviderSettings()));
        tools.DropDownItems.Add(CreateMenu("Compiler & Language Settings", (_, _) => OpenCompilerSettings()));
        tools.DropDownItems.Add(new ToolStripSeparator());
        tools.DropDownItems.Add(CreateMenu("System Information & Diagnostics", (_, _) => OpenSingleton<SystemInformationDocumentForm>(() => new SystemInformationDocumentForm())));
        tools.DropDownItems.Add(CreateMenu("Application Log", (_, _) => OpenSingleton<ApplicationLogDocumentForm>(() => new ApplicationLogDocumentForm(_logs))));
        tools.DropDownItems.Add(CreateMenu("Git Commit", (_, _) => OpenGitCommitDocument()));
        tools.DropDownItems.Add(CreateMenu("Garbage File Cleanup Settings", (_, _) => OpenGarbageFileSettings()));
        tools.DropDownItems.Add(CreateMenu("Network Server Settings", (_, _) => OpenNetworkServerSettings()));
        _basicMenu = new ToolStripMenuItem("&BASIC") { Enabled = false };
        _basicMenu.DropDownItems.Add(CreateMenu("Format Source", (_, _) => ActiveKatjeCompilerDocument()?.FormatSource()));
        _basicMenu.DropDownItems.Add(CreateMenu("Renumber Lines", (_, _) => ActiveKatjeCompilerDocument()?.RenumberLines()));
        _basicMenu.DropDownItems.Add(CreateMenu("View Generated C", (_, _) => ActiveKatjeCompilerDocument()?.ShowGeneratedC()));
        _basicMenu.DropDownItems.Add(CreateMenu("Step Interpreter (F10)", (_, _) => ActiveKatjeCompilerDocument()?.StepInterpreter(), Keys.F10));
        _basicMenu.DropDownItems.Add(CreateMenu("Compile (F7)", (_, _) => ActiveKatjeCompilerDocument()?.CompileAsync(), Keys.F7));
        var arduino = new ToolStripMenuItem("&Arduino");
        arduino.DropDownItems.Add(CreateMenu("New Arduino Board Project...", (_, _) => OpenArduinoProjectCreator()));
        arduino.DropDownItems.Add(CreateMenu("Open Arduino Board Project...", (_, _) => OpenArduinoProjectPicker()));
        arduino.DropDownItems.Add(new ToolStripSeparator());
        arduino.DropDownItems.Add(CreateMenu("Board Manager...", (_, _) => OpenArduinoBoardManager()));
        arduino.DropDownItems.Add(CreateMenu("Check Connected Boards...", (_, _) => OpenConnectedArduinoBoards()));
        arduino.DropDownItems.Add(CreateMenu("Serial Port Listener...", (_, _) => OpenArduinoSerialListener()));
        arduino.DropDownItems.Add(new ToolStripSeparator());
        _arduinoCompileMenuItem = CreateMenu("Compile active Arduino project (F7)", (_, _) => CompileActiveArduinoProject(), Keys.F7);
        _arduinoCompileMenuItem.Enabled = false;
        _arduinoGenerateMenuItem = CreateMenu("Generate combined C/C++ code", (_, _) => GenerateActiveArduinoCode());
        _arduinoGenerateMenuItem.Enabled = false;
        _arduinoUploadMenuItem = CreateMenu("Upload active Arduino project...", (_, _) => UploadActiveArduinoProject());
        _arduinoUploadMenuItem.Enabled = false;
        arduino.DropDownItems.AddRange([_arduinoCompileMenuItem, _arduinoGenerateMenuItem, _arduinoUploadMenuItem]);
        arduino.DropDownItems.Add(new ToolStripSeparator());
        _arduinoProjectActionsMenu = new ToolStripMenuItem("Active Project Actions");
        _arduinoProjectActionsMenu.DropDownItems.Add(CreateMenu("Save project", (_, _) => SaveActiveSource(), Keys.Control | Keys.S));
        _arduinoProjectActionsMenu.DropDownItems.Add(CreateMenu("Add C source section...", (_, _) => AddArduinoSourceSection()));
        _arduinoProjectActionsMenu.DropDownItems.Add(CreateMenu("Detect connected boards and ports", (_, _) => RefreshArduinoPorts()));
        _arduinoProjectActionsMenu.DropDownItems.Add(CreateMenu("Install selected board core", (_, _) => InstallArduinoCore()));
        _arduinoProjectActionsMenu.DropDownItems.Add(CreateMenu("Install Arduino library...", (_, _) => InstallArduinoLibrary()));
        _arduinoProjectActionsMenu.DropDownItems.Add(CreateMenu("Start serial monitor", (_, _) => StartArduinoSerialMonitor()));
        _arduinoProjectActionsMenu.DropDownItems.Add(CreateMenu("Stop serial monitor", (_, _) => StopArduinoSerialMonitor()));
        _arduinoProjectActionsMenu.Enabled = false;
        arduino.DropDownItems.Add(_arduinoProjectActionsMenu);
        var browser = new ToolStripMenuItem("&Browse");
        browser.DropDownItems.Add(CreateMenu("Open Folder Browser", (_, _) => OpenFolderBrowser()));
        browser.DropDownItems.Add(CreateMenu("Open File Browser (user folder)", (_, _) => OpenFileBrowser(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))));
        browser.DropDownItems.Add(new ToolStripSeparator());
        browser.DropDownItems.Add(CreateMenu("Open default browser", (_, _) => _ = OpenDefaultBrowserAsync()));
        browser.DropDownItems.Add(CreateMenu("Manage sessions and cookie storage", (_, _) => BrowserWorkspace.OpenSessions(this, _webBrowser, Report,
            _browserAiAnalysis.CreatePrivacyAnalysisCallback())));
        browser.DropDownItems.Add(CreateMenu("Manage favorites", (_, _) => BrowserWorkspace.OpenFavorites(this, _webBrowser, Report,
            _browserAiAnalysis.CreatePrivacyAnalysisCallback())));
        var ai = new ToolStripMenuItem("&AI");
        ai.DropDownItems.Add(CreateMenu("Tasks...", (_, _) => OpenTaskManager(), Keys.Control | Keys.Shift | Keys.T));
        ai.DropDownItems.Add(new ToolStripSeparator());
        ai.DropDownItems.Add(CreateMenu("Chat", (_, _) => OpenChat()));
        var windows = new ToolStripMenuItem("&Window");
        windows.DropDownItems.Add(CreateMenu("Cascade", (_, _) => LayoutMdi(MdiLayout.Cascade)));
        windows.DropDownItems.Add(CreateMenu("Tile horizontally", (_, _) => LayoutMdi(MdiLayout.TileHorizontal)));
        windows.DropDownItems.Add(CreateMenu("Tile vertically", (_, _) => LayoutMdi(MdiLayout.TileVertical)));
        windows.DropDownItems.Add(CreateMenu("Arrange icons", (_, _) => LayoutMdi(MdiLayout.ArrangeIcons)));
        windows.DropDownItems.Add(CreateMenu("Close Active Document", (_, _) => ActiveMdiChild?.Close(), Keys.Control | Keys.F4));
        windows.DropDownItems.Add(CreateMenu("Close all documents", (_, _) => { foreach (Form child in MdiChildren.ToArray()) child.Close(); }));
        var help = new ToolStripMenuItem("&Help");
        help.DropDownItems.Add(CreateMenu("Manual", (_, _) => OpenManual()));
        help.DropDownItems.Add(CreateMenu("Arduino Board Projects", (_, _) => OpenCoreManual("ArduinoProjects.md", "Arduino Board Projects")));
        help.DropDownItems.Add(new ToolStripSeparator());
        var languageManuals = new ToolStripMenuItem("Language References");
        foreach (ILanguageCore languageCore in CompilerCore.Languages.OrderBy(core => core.Name, StringComparer.OrdinalIgnoreCase))
        {
            string extension = languageCore.SourceExtensions.First();
            languageManuals.DropDownItems.Add(CreateMenu(languageCore.Name, (_, _) => OpenLanguageManual(extension)));
        }
        help.DropDownItems.Add(languageManuals);
        var coreManuals = new ToolStripMenuItem("Core Library Manuals");
        coreManuals.DropDownItems.Add(CreateMenu("Runtime Core Architecture", (_, _) => OpenCoreManual("Core\\RuntimeCore\\Manual.md", "Runtime Core Architecture")));
        coreManuals.DropDownItems.Add(CreateMenu("Runtime Core Native Examples and API Bindings", (_, _) => OpenCoreManual("Core\\RuntimeCore\\LanguageExamples.md", "Runtime Core Native Examples and API Bindings")));
        coreManuals.DropDownItems.Add(new ToolStripSeparator());
        coreManuals.DropDownItems.Add(CreateMenu("MathCore", (_, _) => OpenCoreManual("Core\\MathCore\\Manual.md", "MathCore")));
        coreManuals.DropDownItems.Add(CreateMenu("ConsoleCore", (_, _) => OpenCoreManual("Core\\ConsoleCore\\Manual.md", "ConsoleCore")));
        coreManuals.DropDownItems.Add(CreateMenu("GraphicsCore", (_, _) => OpenCoreManual("Core\\GraphicsCore\\Manual.md", "GraphicsCore")));
        coreManuals.DropDownItems.Add(CreateMenu("AudioCore", (_, _) => OpenCoreManual("Core\\Runtime\\AudioCore\\Manual.md", "AudioCore")));
        coreManuals.DropDownItems.Add(CreateMenu("ChartCore", (_, _) => OpenCoreManual("Core\\ChartCore\\Manual.md", "ChartCore")));
        coreManuals.DropDownItems.Add(CreateMenu("EventCore", (_, _) => OpenCoreManual("Core\\Runtime\\EventCore\\Manual.md", "EventCore")));
        coreManuals.DropDownItems.Add(CreateMenu("KeyboardCore", (_, _) => OpenCoreManual("Core\\Runtime\\KeyboardCore\\Manual.md", "KeyboardCore")));
        coreManuals.DropDownItems.Add(CreateMenu("MouseCore", (_, _) => OpenCoreManual("Core\\Runtime\\MouseCore\\Manual.md", "MouseCore")));
        coreManuals.DropDownItems.Add(CreateMenu("SysInfoCore", (_, _) => OpenCoreManual("Core\\Runtime\\SysInfoCore\\Manual.md", "SysInfoCore")));
        coreManuals.DropDownItems.Add(CreateMenu("DiskCore", (_, _) => OpenCoreManual("Core\\Runtime\\DiskCore\\Manual.md", "DiskCore")));
        coreManuals.DropDownItems.Add(CreateMenu("NetworkCore", (_, _) => OpenCoreManual("Core\\Runtime\\NetworkCore\\Manual.md", "NetworkCore")));
        coreManuals.DropDownItems.Add(CreateMenu("SerialCore", (_, _) => OpenCoreManual("Core\\Runtime\\SerialCore\\Manual.md", "SerialCore")));
        coreManuals.DropDownItems.Add(CreateMenu("SQLiteCore", (_, _) => OpenCoreManual("Core\\SQLiteCore\\Manual.md", "SQLiteCore")));
        coreManuals.DropDownItems.Add(CreateMenu("FileCore", (_, _) => OpenCoreManual("Core\\FileCore\\Manual.md", "FileCore")));
        coreManuals.DropDownItems.Add(new ToolStripSeparator());
        coreManuals.DropDownItems.Add(CreateMenu("KatjeCompiler Language Core", (_, _) => OpenCoreManual("Core\\BasicCore\\Manual.md", "KatjeCompiler Language Core")));
        coreManuals.DropDownItems.Add(CreateMenu("C Language Core", (_, _) => OpenCoreManual("Core\\CCore\\Manual.md", "C Language Core")));
        coreManuals.DropDownItems.Add(CreateMenu("Classic Pascal Language Core", (_, _) => OpenCoreManual("Core\\PascalCore\\Manual.md", "Classic Pascal Language Core")));
        coreManuals.DropDownItems.Add(CreateMenu("Fortran 77 Language Core", (_, _) => OpenCoreManual("Core\\Fortran77Core\\Manual.md", "Fortran 77 Language Core")));
        coreManuals.DropDownItems.Add(CreateMenu("ALGOL 60 Language Core", (_, _) => OpenCoreManual("Core\\Algol60Core\\Manual.md", "ALGOL 60 Language Core")));
        coreManuals.DropDownItems.Add(CreateMenu("Forth Language Core", (_, _) => OpenCoreManual("Core\\ForthCore\\Manual.md", "Forth Language Core")));
        coreManuals.DropDownItems.Add(CreateMenu("B Language Core", (_, _) => OpenCoreManual("Core\\BCore\\Manual.md", "B Language Core")));
        coreManuals.DropDownItems.Add(CreateMenu("BCPL Language Core", (_, _) => OpenCoreManual("Core\\BcplCore\\Manual.md", "BCPL Language Core")));
        coreManuals.DropDownItems.Add(CreateMenu("AWK Language Core", (_, _) => OpenCoreManual("Core\\AwkCore\\Manual.md", "AWK Language Core")));
        coreManuals.DropDownItems.Add(CreateMenu("Lisp Language Core", (_, _) => OpenCoreManual("Core\\LispCore\\Manual.md", "Lisp Language Core")));
        coreManuals.DropDownItems.Add(CreateMenu("Language Core Contract", (_, _) => OpenCoreManual("Core\\LanguageCore\\Manual.md", "Language Core Contract")));
        help.DropDownItems.Add(coreManuals);
        help.DropDownItems.Add(new ToolStripSeparator());
        help.DropDownItems.Add(CreateMenu("About KatjeCompiler", (_, _) => OpenManual()));
        var menu = new MenuStrip { MdiWindowListItem = windows };
        menu.Items.AddRange([file, edit, view, _basicMenu, arduino, browser, ai, tools, windows, help]);
        return menu;
    }

    private ToolStrip BuildToolbar()
    {
        var toolbar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top, ImageScalingSize = new Size(20, 20) };
        toolbar.Items.Add(new ToolStripButton("New Project", null, (_, _) => OpenProjectCreator()) { ToolTipText = "Create a project in any supported language" });
        toolbar.Items.Add(new ToolStripButton("Open Project", null, (_, _) => OpenProjectCreator(showExistingProjects: true)) { ToolTipText = "Find and open an existing project" });
        toolbar.Items.Add(new ToolStripButton("Open Source", null, (_, _) => OpenKatjeCompilerPicker()) { ToolTipText = "Open a source file" });
        _saveBasicToolbarButton = new ToolStripButton("Save", null, (_, _) => SaveActiveSource()) { ToolTipText = "Save the active source document", Enabled = false };
        toolbar.Items.Add(_saveBasicToolbarButton);
        _compileToolbarButton = new ToolStripButton("Compile (F7)", null, (_, _) => CompileActiveProgram()) { ToolTipText = "Build the active programming or Arduino project", Enabled = false };
        toolbar.Items.Add(_compileToolbarButton);
        _transpileToolbarButton = new ToolStripButton("Transpile", null, (_, _) => TranspileActiveProgram()) { ToolTipText = "Translate the active source without compiling it", Enabled = false };
        toolbar.Items.Add(_transpileToolbarButton);
        toolbar.Items.Add(new ToolStripSeparator());
        _aiTasksToolbarButton = new ToolStripButton("AI Tasks", null, (_, _) => OpenTaskManager()) { ToolTipText = "View, cancel, retry, and review AI background tasks" };
        toolbar.Items.Add(_aiTasksToolbarButton);
        toolbar.Items.Add(new ToolStripButton("AI Chat", null, (_, _) => OpenChat()) { ToolTipText = "Open AI Chat" });
        toolbar.Items.Add(new ToolStripSeparator());
        toolbar.Items.Add(new ToolStripButton("Settings", null, (_, _) => OpenCompilerSettings()) { ToolTipText = "Configure compilers, language, and workspace settings" });
        toolbar.Items.Add(new ToolStripButton("Diagnostics", null, (_, _) => OpenSingleton<SystemInformationDocumentForm>(() => new SystemInformationDocumentForm())) { ToolTipText = "System Information and Application Diagnostics" });
        var layouts = new ToolStripDropDownButton("Window Layout") { ToolTipText = "Arrange open documents" };
        layouts.DropDownItems.Add(CreateMenu("Cascade", (_, _) => LayoutMdi(MdiLayout.Cascade)));
        layouts.DropDownItems.Add(CreateMenu("Tile Horizontally", (_, _) => LayoutMdi(MdiLayout.TileHorizontal)));
        layouts.DropDownItems.Add(CreateMenu("Tile Vertically", (_, _) => LayoutMdi(MdiLayout.TileVertical)));
        toolbar.Items.Add(layouts);
        return toolbar;
    }

    private void CompileActiveProgram()
    {
        if (ActiveMdiChild is KatjeCompilerDocument basic) _ = basic.CompileAsync();
        else if (ActiveMdiChild is SourceCodeDocument source) source.CompileProgram();
        else if (ActiveMdiChild is ArduinoProjectDocument arduino) _ = arduino.CompileProgram();
    }

    private void TranspileActiveProgram()
    {
        if (ActiveMdiChild is KatjeCompilerDocument basic) _ = basic.TranspileAsync();
        else if (ActiveMdiChild is SourceCodeDocument source) source.TranspileProgram();
    }

    private void UpdateAiTasksToolbarButton(object? sender, EventArgs args)
    {
        if (IsDisposed || Disposing || !IsHandleCreated) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(() => UpdateAiTasksToolbarButton(sender, args)); }
            catch (InvalidOperationException) when (IsDisposed || Disposing) { }
            return;
        }
        if (_aiTasksToolbarButton is null) return;
        IReadOnlyList<AiTaskRecord> tasks = _aiTasks.GetTasks();
        int active = tasks.Count(task => task.Status is AiTaskStatus.Queued or AiTaskStatus.Running);
        int failed = tasks.Count(task => task.Status == AiTaskStatus.Failed);
        _aiTasksToolbarButton.Text = active > 0 ? $"AI Tasks ({active} active)" : failed > 0 ? $"AI Tasks ({failed} failed)" : "AI Tasks";
    }

    private void OpenProjectCreator(bool showExistingProjects = false)
    {
        var document = new BasicProjectDocument(_compilerSettings, _projectExamples, _aiTasks, OpenCreatedProject, Report, showExistingProjects) { MdiParent = this };
        _layout.RestoreAndTrack(document, $"NewBasicProject:{Guid.NewGuid():N}", sharedSizeKey: nameof(BasicProjectDocument));
        document.Show();
        document.Activate();
    }

    private void OpenArduinoProjectCreator(bool showExistingProjects = false)
    {
        var document = new ArduinoProjectCreatorDocument(_compilerSettings, _aiTasks, _dataDirectory, OpenArduinoProject,
            Report, _arduinoBoardCache, showExistingProjects) { MdiParent = this };
        _layout.RestoreAndTrack(document, $"NewArduinoProject:{Guid.NewGuid():N}", sharedSizeKey: nameof(ArduinoProjectCreatorDocument));
        document.Show();
        document.Activate();
    }

    private void OpenConnectedArduinoBoards() => OpenSingleton<ArduinoConnectedBoardsDocument>(
        () => new ArduinoConnectedBoardsDocument(_compilerSettings, _aiTasks, _dataDirectory, Report));

    private void OpenArduinoBoardManager() => OpenSingleton<ArduinoBoardManagerDocument>(
        () => new ArduinoBoardManagerDocument(new ArduinoBoardManagerService(_dataDirectory), _aiTasks, Report));

    private void OpenArduinoProjectPicker() => OpenArduinoProjectCreator(showExistingProjects: true);

    private void OpenArduinoSerialListener()
    {
        var document = new ArduinoSerialListenerDocument(_compilerSettings, _aiTasks, _dataDirectory, Report) { MdiParent = this };
        _layout.RestoreAndTrack(document, $"ArduinoSerialListener:{Guid.NewGuid():N}", sharedSizeKey: nameof(ArduinoSerialListenerDocument));
        document.Show();
        document.Activate();
    }

    private void CompileActiveArduinoProject()
    {
        if (ActiveMdiChild is ArduinoProjectDocument document) _ = document.CompileProgram();
    }

    private void GenerateActiveArduinoCode()
    {
        if (ActiveMdiChild is ArduinoProjectDocument document) _ = document.GenerateSharedCodeProgram();
    }

    private void UploadActiveArduinoProject()
    {
        if (ActiveMdiChild is ArduinoProjectDocument document) _ = document.UploadProgram();
    }

    private void AddArduinoSourceSection()
    {
        if (ActiveMdiChild is ArduinoProjectDocument document) _ = document.AddSourceSectionProgram();
    }

    private void RefreshArduinoPorts()
    {
        if (ActiveMdiChild is ArduinoProjectDocument document) _ = document.RefreshConnectedBoardsProgram();
    }

    private void InstallArduinoCore()
    {
        if (ActiveMdiChild is ArduinoProjectDocument document) _ = document.InstallBoardCoreProgram();
    }

    private void InstallArduinoLibrary()
    {
        if (ActiveMdiChild is ArduinoProjectDocument document) _ = document.InstallLibraryProgram();
    }

    private void StartArduinoSerialMonitor()
    {
        if (ActiveMdiChild is ArduinoProjectDocument document) _ = document.StartSerialMonitorProgram();
    }

    private void StopArduinoSerialMonitor()
    {
        if (ActiveMdiChild is ArduinoProjectDocument document) document.StopSerialMonitorProgram();
    }

    private void OpenArduinoProject(string projectDirectory)
    {
        string fullDirectory = Path.GetFullPath(projectDirectory);
        ArduinoProjectDocument? existing = MdiChildren.OfType<ArduinoProjectDocument>()
            .FirstOrDefault(document => string.Equals(document.ProjectDirectory, fullDirectory, StringComparison.OrdinalIgnoreCase));
        if (existing is not null) { existing.Activate(); return; }
        var document = new ArduinoProjectDocument(fullDirectory, _compilerSettings, _aiTasks, _providerVault, _catalog,
            _dataDirectory, _arduinoBoardCache, Report, OpenProjectFile) { MdiParent = this };
        _layout.RestoreAndTrack(document, $"ArduinoProject:{Guid.NewGuid():N}", sharedSizeKey: nameof(ArduinoProjectDocument));
        TrackSourceDocument(document);
        document.Show();
        document.Activate();
    }

    private async void OpenCreatedProject(string sourcePath, string? initialPrompt)
    {
        try
        {
            OpenSourceDocument(sourcePath);
            if (string.IsNullOrWhiteSpace(initialPrompt)) return;

            string fullPath = Path.GetFullPath(sourcePath);
            Form? sourceDocument = MdiChildren.FirstOrDefault(child => child switch
            {
                KatjeCompilerDocument basic => string.Equals(basic.SourcePath, fullPath, StringComparison.OrdinalIgnoreCase),
                SourceCodeDocument editor => string.Equals(editor.SourcePath, fullPath, StringComparison.OrdinalIgnoreCase),
                _ => false
            });
            Task sourceReady = sourceDocument switch
            {
                KatjeCompilerDocument basic => basic.SourceReady,
                SourceCodeDocument editor => editor.SourceReady,
                _ => throw new InvalidOperationException("The new project source document could not be opened.")
            };
            await sourceReady;
            if (sourceDocument.IsDisposed || Disposing) return;

            string source = string.Empty;
            Func<string, bool> applyCode = sourceDocument switch
            {
                KatjeCompilerDocument basic => code => basic.ApplyAiCode(code, source),
                SourceCodeDocument editor => code => editor.ApplyAiCode(code, source),
                _ => _ => false
            };
            OpenLanguageAssistant(CompilerCore.GetLanguage(Path.GetExtension(fullPath)), source, fullPath, applyCode,
                initialPrompt, submitInitialPrompt: true);
        }
        catch (Exception exception) { Report(exception, "Open newly created project"); }
    }

    public bool IsProjectRunActive(string projectSourcePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectSourcePath);
        string key = ProjectRunKey(projectSourcePath);
        lock (_activeProjectRuns) return _activeProjectRuns.Contains(key);
    }

    public IDisposable? TryReserveProjectRun(string projectSourcePath, Action<bool> runningStatusChanged)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectSourcePath);
        ArgumentNullException.ThrowIfNull(runningStatusChanged);
        string key = ProjectRunKey(projectSourcePath);
        lock (_activeProjectRuns)
            if (!_activeProjectRuns.Add(key)) return null;
        try
        {
            runningStatusChanged(true);
            return new ProjectRunReservation(this, key, runningStatusChanged);
        }
        catch
        {
            lock (_activeProjectRuns) _activeProjectRuns.Remove(key);
            throw;
        }
    }

    private static string ProjectRunKey(string projectSourcePath)
    {
        string projectDirectory = Path.GetDirectoryName(Path.GetFullPath(projectSourcePath))!;
        if (Path.GetFileName(projectDirectory).Equals("src", StringComparison.OrdinalIgnoreCase))
            projectDirectory = Directory.GetParent(projectDirectory)?.FullName ?? projectDirectory;
        return Path.TrimEndingDirectorySeparator(projectDirectory);
    }

    private void ReleaseProjectRun(string key, Action<bool> runningStatusChanged)
    {
        lock (_activeProjectRuns)
            if (!_activeProjectRuns.Remove(key)) return;
        runningStatusChanged(false);
    }

    private sealed class ProjectRunReservation(MdiMainForm owner, string key, Action<bool> statusChanged) : IDisposable
    {
        private MdiMainForm? _owner = owner;
        public void Dispose() => Interlocked.Exchange(ref _owner, null)?.ReleaseProjectRun(key, statusChanged);
    }

    public void OpenCompiledProgramTerminal(string title, string taskName, Func<CancellationToken, Task<ProcessStartInfo>> startInfoFactory,
        Action<Exception, string> report, IDisposable runReservation)
    {
        ArgumentNullException.ThrowIfNull(runReservation);
        var terminal = new CompiledProgramTerminalDocument(title, taskName, _aiTasks, startInfoFactory, report, runReservation) { MdiParent = this };
        _layout.RestoreAndTrack(terminal, $"CompiledProgramTerminal:{Guid.NewGuid():N}", sharedSizeKey: nameof(CompiledProgramTerminalDocument));
        terminal.Show();
        terminal.Activate();
    }

    private void OpenGitCommitDocument()
    {
        GitCommitDocument? existing = MdiChildren.OfType<GitCommitDocument>().FirstOrDefault();
        if (existing is not null)
        {
            if (existing.WindowState == FormWindowState.Minimized) existing.WindowState = FormWindowState.Normal;
            existing.Activate();
            return;
        }
        var document = new GitCommitDocument(_aiTasks, Report) { MdiParent = this };
        _layout.RestoreAndTrack(document, nameof(GitCommitDocument), sharedSizeKey: nameof(GitCommitDocument));
        document.Show();
        document.Activate();
    }

    public void OpenProjectFile(string path) => OpenSharedFile(path);

    private void OpenSourceDocument(string sourcePath) => OpenSourceDocument(sourcePath, startupRestore: false);

    private void OpenSourceDocument(string sourcePath, bool startupRestore)
    {
        string fullPath = Path.GetFullPath(sourcePath);
        Form? existing = MdiChildren.FirstOrDefault(child => child switch
        {
            KatjeCompilerDocument basic => string.Equals(basic.SourcePath, fullPath, StringComparison.OrdinalIgnoreCase),
            SourceCodeDocument source => string.Equals(source.SourcePath, fullPath, StringComparison.OrdinalIgnoreCase),
            ArduinoProjectDocument arduino => ArduinoProjectWorkspaceService.TryFindProjectDirectory(fullPath, out string projectDirectory) &&
                string.Equals(arduino.ProjectDirectory, projectDirectory, StringComparison.OrdinalIgnoreCase),
            _ => false
        });
        if (existing is not null)
        {
            existing.Activate();
            return;
        }
        Form? restoringDocument = null;
        Action<Exception, string> report = startupRestore
            ? (exception, action) =>
            {
                Log.Warning(exception, "Could not restore KatjeCompiler source document for {Action}", action);
                restoringDocument?.Close();
            }
            : Report;
        if (ArduinoProjectWorkspaceService.TryFindProjectDirectory(fullPath, out string arduinoProjectDirectory))
        {
            var arduinoDocument = new ArduinoProjectDocument(arduinoProjectDirectory, _compilerSettings, _aiTasks, _providerVault, _catalog,
                _dataDirectory, _arduinoBoardCache, report, OpenProjectFile) { MdiParent = this };
            restoringDocument = arduinoDocument;
            _layout.RestoreAndTrack(arduinoDocument, $"ArduinoProject:{Guid.NewGuid():N}", sharedSizeKey: nameof(ArduinoProjectDocument));
            TrackSourceDocument(arduinoDocument);
            arduinoDocument.Show();
            arduinoDocument.Activate();
            return;
        }
        if (Path.GetExtension(fullPath).Equals(".bas", StringComparison.OrdinalIgnoreCase))
        {
            var document = new KatjeCompilerDocument(fullPath, report, SetStatus, _aiTasks, _compilerSettings) { MdiParent = this };
            restoringDocument = document;
            _layout.RestoreAndTrack(document, $"KatjeCompiler:{Guid.NewGuid():N}", sharedSizeKey: nameof(KatjeCompilerDocument));
            TrackSourceDocument(document);
            document.Show();
            document.Activate();
            return;
        }
        var sourceDocument = new SourceCodeDocument(fullPath, report, _aiTasks, _compilerSettings) { MdiParent = this };
        restoringDocument = sourceDocument;
        _layout.RestoreAndTrack(sourceDocument, $"SourceCode:{Guid.NewGuid():N}", sharedSizeKey: nameof(SourceCodeDocument));
        TrackSourceDocument(sourceDocument);
        sourceDocument.Show();
        sourceDocument.Activate();
    }

    private void OpenKatjeCompilerDocument(string? sourcePath = null) => OpenKatjeCompilerDocument(sourcePath, Report);

    private void OpenKatjeCompilerDocument(string? sourcePath, Action<Exception, string> report)
    {
        var document = new KatjeCompilerDocument(sourcePath, report, SetStatus, _aiTasks, _compilerSettings) { MdiParent = this };
        _layout.RestoreAndTrack(document, $"KatjeCompiler:{Guid.NewGuid():N}", sharedSizeKey: nameof(KatjeCompilerDocument));
        TrackSourceDocument(document);
        document.Show();
        document.Activate();
    }

    private void TrackSourceDocument(Form document)
    {
        if (document is SourceCodeDocument source)
            source.SourcePathChanged += _ => QueueOpenProjectSave();
        if (document is KatjeCompilerDocument basic)
            basic.SourcePathChanged += _ => QueueOpenProjectSave();
        if (document is ArduinoProjectDocument arduino)
            arduino.SourcePathChanged += _ => QueueOpenProjectSave();
        document.FormClosed += (_, _) => QueueOpenProjectSave();
        QueueOpenProjectSave();
    }

    private async Task RestoreOpenProjectsAsync()
    {
        _restoringOpenProjects = true;
        bool restored = false;
        try
        {
            string[] paths = await _aiTasks.Enqueue("Restore open projects", async context =>
            {
                string sessionPath = Path.Combine(_settingsDirectory, "open-projects.json");
                if (!File.Exists(sessionPath)) return [];
                string json = await File.ReadAllTextAsync(sessionPath, context.CancellationToken).ConfigureAwait(false);
                string[] savedPaths = JsonSerializer.Deserialize<string[]>(json) ?? [];
                var availablePaths = new List<string>(savedPaths.Length);
                foreach (string? savedPath in savedPaths)
                {
                    context.CancellationToken.ThrowIfCancellationRequested();
                    if (string.IsNullOrWhiteSpace(savedPath)) continue;
                    try
                    {
                        string fullPath = Path.GetFullPath(savedPath);
                        if (!CompilerCore.IsSupportedExtension(Path.GetExtension(fullPath)))
                        {
                            Log.Warning("Skipping unsupported project source during startup restore: {SourcePath}", fullPath);
                            continue;
                        }
                        if (!File.Exists(fullPath))
                        {
                            Log.Warning("Skipping missing project source during startup restore: {SourcePath}", fullPath);
                            continue;
                        }
                        await using var source = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous);
                        availablePaths.Add(fullPath);
                    }
                    catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException or IOException or UnauthorizedAccessException)
                    {
                        Log.Warning(exception, "Skipping invalid project source path during startup restore");
                    }
                }
                return availablePaths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            });
            foreach (string path in paths) OpenSourceDocument(path, startupRestore: true);
            restored = true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Log.Warning(exception, "Could not restore open KatjeCompiler projects");
        }
        finally
        {
            _restoringOpenProjects = false;
        }
        if (restored) await PersistOpenProjectsAsync();
    }

    private void QueueOpenProjectSave()
    {
        if (!_restoringOpenProjects) _ = PersistOpenProjectsAsync();
    }

    private async Task PersistOpenProjectsAsync()
    {
        if (_restoringOpenProjects || IsDisposed || Disposing) return;
        try
        {
            string[] paths = MdiChildren.Select(child => child switch
                {
                    KatjeCompilerDocument basic => basic.SourcePath,
                    SourceCodeDocument source => source.SourcePath,
                    ArduinoProjectDocument arduino => arduino.SourcePath,
                    _ => null
                })
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Select(path => Path.GetFullPath(path!))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            await _aiTasks.Enqueue("Save open project session", async context =>
            {
                Directory.CreateDirectory(_settingsDirectory);
                string sessionPath = Path.Combine(_settingsDirectory, "open-projects.json");
                await File.WriteAllTextAsync(sessionPath, JsonSerializer.Serialize(paths, new JsonSerializerOptions { WriteIndented = true }), context.CancellationToken).ConfigureAwait(false);
                return true;
            });
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Log.Warning(exception, "Could not save open KatjeCompiler projects");
        }
    }

    private void OpenKatjeCompilerPicker()
    {
        var picker = new BasicSourcePickerDocument(OpenSourceDocument) { MdiParent = this };
        _layout.RestoreAndTrack(picker, $"BasicSourcePicker:{Guid.NewGuid():N}", sharedSizeKey: nameof(BasicSourcePickerDocument));
        picker.Show();
        picker.Activate();
    }

    private KatjeCompilerDocument? ActiveKatjeCompilerDocument() => ActiveMdiChild as KatjeCompilerDocument;

    private void SaveActiveSource()
    {
        if (ActiveMdiChild is KatjeCompilerDocument basic) basic.SaveProgram();
        else if (ActiveMdiChild is SourceCodeDocument source) source.SaveProgram();
        else if (ActiveMdiChild is ArduinoProjectDocument arduino) arduino.SaveProgram();
    }

    private void SaveActiveSourceAs()
    {
        if (ActiveMdiChild is KatjeCompilerDocument basic) basic.SaveProgramAs();
        else if (ActiveMdiChild is SourceCodeDocument source) source.SaveProgramAs();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.S) && ActiveMdiChild is KatjeCompilerDocument or SourceCodeDocument or ArduinoProjectDocument)
        {
            SaveActiveSource();
            return true;
        }
        if (keyData == Keys.F7 && ActiveMdiChild is SourceCodeDocument sourceBuild)
        {
            sourceBuild.CompileProgram();
            return true;
        }
        if (keyData == Keys.F7 && ActiveMdiChild is ArduinoProjectDocument arduinoBuild)
        {
            _ = arduinoBuild.CompileProgram();
            return true;
        }
        if (keyData == Keys.F7 && ActiveKatjeCompilerDocument() is { } compileDocument)
        {
            _ = compileDocument.CompileAsync();
            return true;
        }
        if (keyData == Keys.F5 && ActiveMdiChild is SourceCodeDocument sourceRun)
        {
            sourceRun.RunCompiledProgram();
            return true;
        }
        if (keyData == Keys.F5 && ActiveKatjeCompilerDocument() is { } runDocument)
        {
            if (runDocument.IsProjectFilesPageActive) _ = runDocument.RefreshProjectFilesAsync();
            else runDocument.RunInterpreter();
            return true;
        }
        if (keyData == Keys.F10 && ActiveKatjeCompilerDocument() is { } stepDocument)
        {
            stepDocument.StepInterpreter();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    public void OpenPath(string path)
    {
        try
        {
            string fullPath = Path.GetFullPath(path.Trim().Trim('"'));
            if (Directory.Exists(fullPath)) OpenFileBrowser(fullPath);
            else if (File.Exists(fullPath)) OpenSharedFile(fullPath);
            else throw new FileNotFoundException("The selected path was not found.", fullPath);
        }
        catch (Exception exception) { ShowException($"Open path: {path}", exception); }
    }

    private void OpenSharedFile(string path)
    {
        if (CompilerCore.IsSupportedExtension(Path.GetExtension(path)))
        {
            OpenSourceDocument(path);
            return;
        }
        CompilerDocumentService.OpenFile(this, path, _layout, Report);
    }

    private void OpenFolderBrowser()
    {
        var document = new FolderBrowserDocument(_layout, OpenSharedFile,
            OpenFileBrowser, Report, addToFavorites: AddFolderFavorite,
            favoritesProvider: GetFolderFavoriteBarEntriesAsync,
            serverProvider: _networkServerSettings.GetServersAsync,
            openFavoritesManager: OpenFolderFavorites,
            openServerSettings: OpenNetworkServerSettings,
            initialFolder: LoadLastFolderBrowserPath(),
            folderSelectionChanged: SaveLastFolderBrowserPath,
            cleanupRulesProvider: _garbageFileSettings.LoadRulesAsync) { MdiParent = this };
        _layout.RestoreAndTrack(document, $"FolderBrowser:{Guid.NewGuid():N}", sharedSizeKey: nameof(FolderBrowserDocument));
        document.Show();
        document.Activate();
    }

    private void OpenFileBrowser(string folder)
    {
        try
        {
            var document = new FileBrowserDocument(folder, OpenSharedFile,
                OpenFileBrowser, Report, addToFavorites: AddFolderFavorite,
                cleanupRulesProvider: _garbageFileSettings.LoadRulesAsync) { MdiParent = this };
            _layout.RestoreAndTrack(document, $"FileBrowser:{Guid.NewGuid():N}", sharedSizeKey: nameof(FileBrowserDocument));
            document.Show();
            document.Activate();
        }
        catch (Exception exception) { ShowException($"Open file browser: {folder}", exception); }
    }

    private void RefreshActiveDocument()
    {
        switch (ActiveMdiChild)
        {
            case FolderBrowserDocument folderBrowser: _ = folderBrowser.RefreshContentsAsync(); break;
            case FileBrowserDocument fileBrowser: _ = fileBrowser.RefreshContentsAsync(); break;
            case KatjeCompilerDocument basic when basic.IsProjectFilesPageActive: _ = basic.RefreshProjectFilesAsync(); break;
            default: ActiveMdiChild?.Refresh(); break;
        }
    }

    private async Task OpenDefaultBrowserAsync()
    {
        try
        {
            await BrowserWorkspace.OpenDefaultBrowserAsync(this, _webBrowser, Report,
                _browserAiAnalysis.CreatePrivacyAnalysisCallback());
            SetStatus("Web browser opened.");
        }
        catch (Exception exception) { ShowException("Open default WebView2 browser", exception); }
    }

    private void OpenChat(string? initialPrompt = null)
    {
        var chat = new BrowserChatDocument(_providerVault, _catalog, _aiTasks, _layout,
            OpenSharedFile, OpenFileBrowser, Report,
            LoadLastFolderBrowserPath, SaveLastFolderBrowserPath) { MdiParent = this };
        if (initialPrompt is not null) chat.SetPrompt(initialPrompt);
        _layout.RestoreAndTrack(chat, $"BrowserChat:{Guid.NewGuid():N}", sharedSizeKey: nameof(BrowserChatDocument));
        chat.Show();
        chat.Activate();
    }

    public void OpenLanguageAssistant(ILanguageCore languageCore, string source, string? sourcePath, Func<string, bool> applyCode,
        string? initialPrompt = null, bool submitInitialPrompt = false, bool validateSourceTranslation = false)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            Report(new InvalidOperationException("Save this source in a named project before using the project AI assistant. AI history is saved in the project folder."),
                "Open project AI assistant");
            return;
        }

        string? sourceDirectory = Path.GetDirectoryName(Path.GetFullPath(sourcePath));
        string? projectDirectory = sourceDirectory is null ? null : Directory.GetParent(sourceDirectory)?.FullName;
        if (projectDirectory is null) throw new InvalidOperationException("The source file is not inside a project source directory.");

        var assistant = new LanguageAssistantDocument(_providerVault, _catalog, _aiTasks, languageCore, source, projectDirectory, applyCode, Report,
            initialPrompt, submitInitialPrompt, validateSourceTranslation)
        {
            MdiParent = this
        };
        _layout.RestoreAndTrack(assistant, $"LanguageAssistant:{Guid.NewGuid():N}", sharedSizeKey: nameof(LanguageAssistantDocument));
        assistant.Show();
        assistant.Activate();
    }

    private void OpenProviderSettings()
    {
        AiProviderManagementDocument? existing = MdiChildren.OfType<AiProviderManagementDocument>().FirstOrDefault();
        if (existing is not null)
        {
            if (existing.WindowState == FormWindowState.Minimized) existing.WindowState = FormWindowState.Normal;
            existing.Activate();
            return;
        }
        var document = new AiProviderManagementDocument(_providerVault, _catalog, _aiTasks, Report) { MdiParent = this };
        _layout.RestoreAndTrack(document, nameof(AiProviderManagementDocument), sharedSizeKey: nameof(AiProviderManagementDocument));
        document.Show();
        document.Activate();
    }

    private void OpenCompilerSettings()
    {
        CompilerSettingsDocument? existing = MdiChildren.OfType<CompilerSettingsDocument>().FirstOrDefault();
        if (existing is not null)
        {
            if (existing.WindowState == FormWindowState.Minimized) existing.WindowState = FormWindowState.Normal;
            existing.Activate();
            return;
        }
        var document = new CompilerSettingsDocument(_compilerSettings, _aiTasks, Report) { MdiParent = this };
        _layout.RestoreAndTrack(document, nameof(CompilerSettingsDocument), sharedSizeKey: nameof(CompilerSettingsDocument));
        document.Show();
        document.Activate();
    }

    private string? LoadLastFolderBrowserPath()
    {
        string path = Path.Combine(_settingsDirectory, "folder-browser.json");
        if (!File.Exists(path)) return null;
        try
        {
            FolderBrowserPreference? preference = JsonSerializer.Deserialize<FolderBrowserPreference>(File.ReadAllText(path));
            return preference is not null && Directory.Exists(preference.LastFolder) ? preference.LastFolder : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Warning(exception, "Could not restore the last KatjeCompiler folder");
            return null;
        }
    }

    private void SaveLastFolderBrowserPath(string folder)
    {
        try
        {
            Directory.CreateDirectory(_settingsDirectory);
            string path = Path.Combine(_settingsDirectory, "folder-browser.json");
            File.WriteAllText(path, JsonSerializer.Serialize(new FolderBrowserPreference(Path.GetFullPath(folder))));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Report(exception, "Save last Folder Browser location");
        }
    }

    private sealed record FolderBrowserPreference(string LastFolder);

    private void OpenFolderFavorites()
    {
        FolderFavoritesDocument? existing = MdiChildren.OfType<FolderFavoritesDocument>().FirstOrDefault();
        if (existing is not null) { existing.Activate(); return; }
        var document = new FolderFavoritesDocument(_webBrowser, OpenFolderFavorite, Report,
            _browserAiAnalysis.CreateFolderFavoriteAnalysisCallback()) { MdiParent = this };
        _layout.RestoreAndTrack(document, "FolderFavorites", sharedSizeKey: nameof(FolderFavoritesDocument));
        document.FormClosed += async (_, _) => await RefreshOpenFolderFavoritesAsync();
        document.Show();
        document.Activate();
    }

    private async void AddFolderFavorite(string path)
    {
        try
        {
            IReadOnlyList<BrowserFolderFavoritePageSummary> pages = await _webBrowser.GetFolderFavoritePagesAsync();
            BrowserFolderFavoritePageSummary? page = pages.FirstOrDefault(item => item.Name.Equals("Favorites", StringComparison.OrdinalIgnoreCase));
            page ??= await _webBrowser.CreateFolderFavoritePageAsync("Favorites");
            string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
            if (string.IsNullOrWhiteSpace(name)) name = path;
            await _webBrowser.AddFolderFavoriteAsync(page.Id, name, path);
            SetStatus($"Added {name} to folder favorites.");
            await RefreshOpenFolderFavoritesAsync();
        }
        catch (Exception exception) { ShowException("Add folder favorite", exception); }
    }

    private async Task<IReadOnlyList<KeyValuePair<string, string>>> GetFolderFavoriteBarEntriesAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<BrowserFolderFavoriteSummary> favorites = await _webBrowser.GetFolderFavoritesAsync(cancellationToken);
        return favorites.Where(favorite => favorite.PageId is not null)
            .Select(favorite => KeyValuePair.Create($"{favorite.PageName}: {favorite.Name}", favorite.Path)).ToArray();
    }

    private async Task RefreshOpenFolderFavoritesAsync()
    {
        foreach (FolderBrowserDocument document in MdiChildren.OfType<FolderBrowserDocument>())
            await document.RefreshFavoritesAsync();
    }

    private async void OpenFolderFavorite(string path)
    {
        try
        {
            FolderBrowserDocument? document = MdiChildren.OfType<FolderBrowserDocument>().FirstOrDefault();
            if (document is null)
            {
                OpenFolderBrowser();
                document = MdiChildren.OfType<FolderBrowserDocument>().LastOrDefault();
            }
            if (document is null) throw new InvalidOperationException("The Folder Browser could not be opened.");
            if (document.WindowState == FormWindowState.Minimized) document.WindowState = FormWindowState.Normal;
            await document.NavigateToFolderAsync(path);
            document.Activate();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            ShowException($"Open folder favorite: {path}", exception);
        }
    }

    private void OpenGarbageFileSettings()
    {
        GarbageFileSettingsDocument? existing = MdiChildren.OfType<GarbageFileSettingsDocument>().FirstOrDefault();
        if (existing is not null)
        {
            if (existing.WindowState == FormWindowState.Minimized) existing.WindowState = FormWindowState.Normal;
            existing.Activate();
            return;
        }
        var document = new GarbageFileSettingsDocument(_garbageFileSettings, Report) { MdiParent = this };
        _layout.RestoreAndTrack(document, nameof(GarbageFileSettingsDocument), sharedSizeKey: nameof(GarbageFileSettingsDocument));
        document.Show();
        document.Activate();
    }

    private void OpenNetworkServerSettings()
    {
        NetworkServersSettingsDocument? existing = MdiChildren.OfType<NetworkServersSettingsDocument>().FirstOrDefault();
        if (existing is not null) { existing.Activate(); return; }
        var document = new NetworkServersSettingsDocument(_networkServerSettings, Report, RefreshOpenServerListsAsync) { MdiParent = this };
        _layout.RestoreAndTrack(document, nameof(NetworkServersSettingsDocument), sharedSizeKey: nameof(NetworkServersSettingsDocument));
        document.Show();
        document.Activate();
    }

    private async Task RefreshOpenServerListsAsync()
    {
        foreach (FolderBrowserDocument document in MdiChildren.OfType<FolderBrowserDocument>())
            await document.LoadConfiguredServersAsync();
    }

    private void OpenTaskManager()
    {
        TaskManagerDocumentForm? existing = MdiChildren.OfType<TaskManagerDocumentForm>().FirstOrDefault();
        if (existing is not null) { existing.Activate(); return; }
        var document = new TaskManagerDocumentForm([(IBackgroundTaskSource)_aiTasks], _layout) { MdiParent = this };
        _layout.RestoreAndTrack(document, "AllTasks", sharedSizeKey: nameof(TaskManagerDocumentForm));
        document.Show();
    }

    private void OpenManual()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Manual.md");
        if (!File.Exists(path)) { ShowException("Open KatjeCompiler manual", new FileNotFoundException("The application manual was not found.", path)); return; }
        CompilerDocumentService.OpenFile(this, path, _layout, Report);
    }

    private async void OpenCoreManual(string relativePath, string title)
    {
        try
        {
            string path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, relativePath));
            bool exists = await _aiTasks.Enqueue($"Open {title} manual", context =>
                Task.FromResult(File.Exists(path)), CancellationToken.None);
            if (!exists) throw new FileNotFoundException($"The {title} manual was not found.", path);
            Form document = CompilerDocumentService.OpenFile(this, path, _layout, Report);
            document.Text = $"{title} — Markdown";
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Report(exception, $"Open {title} manual");
        }
    }

    private async void OpenLanguageManual(string extension)
    {
        try
        {
            ILanguageCore core = CompilerCore.GetLanguage(extension);
            string manual = core.GetManualMarkdown();
            string path = Path.Combine(_settingsDirectory, "LanguageManuals", core.Id + ".md");
            await _aiTasks.Enqueue($"Open {core.Name} manual", async context =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await File.WriteAllTextAsync(path, manual, context.CancellationToken).ConfigureAwait(false);
                return true;
            });
            CompilerDocumentService.OpenFile(this, path, _layout, Report);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Report(exception, "Open language reference");
        }
    }

    private void OpenSingleton<T>(Func<Form> create) where T : Form
    {
        Form? existing = MdiChildren.FirstOrDefault(child => child is T);
        if (existing is not null)
        {
            if (existing.WindowState == FormWindowState.Minimized) existing.WindowState = FormWindowState.Normal;
            existing.Activate();
            return;
        }
        Form document = create();
        document.MdiParent = this;
        _layout.RestoreAndTrack(document, typeof(T).Name, sharedSizeKey: typeof(T).Name);
        document.Show();
    }

    private static ToolStripMenuItem CreateMenu(string label, EventHandler handler, Keys shortcutKeys = Keys.None)
    {
        var item = new ToolStripMenuItem(label) { ShortcutKeys = shortcutKeys };
        item.Click += handler;
        return item;
    }

    private void Report(Exception exception, string action) => ShowException(action, exception);

    private void ShowException(string action, Exception exception)
    {
        Log.Error(exception, "KatjeCompiler action {Action} failed", action);
        SetStatus($"{action} failed: {exception.Message}");
        if (IsDisposed || Disposing) return;
        SharedExceptionDocuments.Show(this, action, exception);
    }

    public void ReportUnhandledException(string action, Exception exception)
    {
        if (IsDisposed || Disposing) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(() => ShowException(action, exception)); }
            catch (InvalidOperationException invokeException) { Log.Error(invokeException, "Could not display Browser exception for {Action}", action); }
            return;
        }
        ShowException(action, exception);
    }

    private void SetStatus(string text)
    {
        _status.Text = text;
        _statusTimer.Stop();
        _statusTimer.Start();
    }

    private void RestoreMainPlacement()
    {
        string path = Path.Combine(_dataDirectory, "main-window.json");
        if (!File.Exists(path)) return;
        try
        {
            MainPlacement? placement = JsonSerializer.Deserialize<MainPlacement>(File.ReadAllText(path));
            if (placement is null || placement.Width < 400 || placement.Height < 300) return;
            Rectangle bounds = new(placement.X, placement.Y, placement.Width, placement.Height);
            if (!Screen.AllScreens.Any(screen => screen.WorkingArea.IntersectsWith(bounds))) StartPosition = FormStartPosition.CenterScreen;
            else { StartPosition = FormStartPosition.Manual; Bounds = bounds; }
            if (placement.Maximized) WindowState = FormWindowState.Maximized;
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Warning(exception, "Could not restore KatjeCompiler main-window placement");
        }
    }

    private void SaveMainPlacement()
    {
        try
        {
            Rectangle bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            Directory.CreateDirectory(_dataDirectory);
            File.WriteAllText(Path.Combine(_dataDirectory, "main-window.json"),
                JsonSerializer.Serialize(new MainPlacement(bounds.X, bounds.Y, bounds.Width, bounds.Height, WindowState == FormWindowState.Maximized)));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Error(exception, "Could not save KatjeCompiler main-window placement");
        }
    }

    private sealed record MainPlacement(int X, int Y, int Width, int Height, bool Maximized);
}
