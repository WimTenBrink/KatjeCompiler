namespace KatjeCompiler.Forms;

public sealed class SourceCodeDocument : Form
{
    private readonly string _extension;
    private readonly ILanguageCore _languageCore;
    private readonly AiTaskQueueService _tasks;
    private readonly BasicCompilerSettingsService _settings;
    private readonly BasicProjectWorkspaceService _workspace = new();
    private readonly Action<Exception, string> _report;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly TaskCompletionSource _sourceReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly System.Windows.Forms.Timer _backupTimer = new() { Interval = 300_000 };
    private readonly FastColoredTextBox _editor = new() { Dock = DockStyle.Fill, WordWrap = false, ShowLineNumbers = true };
    private readonly RichTextBox _output = new() { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = true, Font = new Font("Consolas", 10F) };
    private readonly FastColoredTextBox _generatedC = new() { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false, ShowLineNumbers = true };
    private readonly ToolStripStatusLabel _status = new("Loading source...") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripStatusLabel _cursorStatus = new("Position (X,Y): (1,1)");
    private readonly ToolStripStatusLabel _pathStatus = new();
    private readonly ToolStripComboBox _projectTarget = new() { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = 100 };
    private readonly ProjectSetupPage _setupPage = new();
    private readonly ProjectHelpPage _helpPage;
    private readonly ProjectFilesPage _projectFiles;
    private readonly AutocompleteMenu _completion;
    private string? _sourcePath;
    private bool _dirty;
    private bool _backupInProgress;
    private bool _formatOnSave;
    private bool _loadingTarget;
    private TabControl? _pages;

    private sealed record BuildArtifact(ClangCompilationResult Compilation, ClangCompilationResult? Assembly,
        string? SqliteAssemblyPath, bool AssemblyUnsupported, string GeneratedC, string? SourceWarning);

    public string? SourcePath => _sourcePath;
    public Task SourceReady => _sourceReady.Task;
    public event Action<string?>? SourcePathChanged;

    public SourceCodeDocument(string sourcePath, Action<Exception, string> report, AiTaskQueueService tasks, BasicCompilerSettingsService settings)
    {
        _extension = BasicProjectWorkspaceService.NormalizeSourceExtension(Path.GetExtension(sourcePath));
        if (_extension == ".bas") throw new ArgumentException("Use the BASIC document for .bas files.", nameof(sourcePath));
        _languageCore = CompilerCore.GetLanguage(_extension);
        _helpPage = new ProjectHelpPage(_languageCore, tasks, _lifetime.Token);
        _sourcePath = sourcePath;
        _report = report;
        _tasks = tasks;
        _settings = settings;
        _projectFiles = new ProjectFilesPage(_tasks, ResolveProjectDirectoryAsync, OpenProjectFile, _report);
        _completion = new AutocompleteMenu(_editor)
        {
            MinFragmentLength = 1,
            SearchPattern = @"[\w#]+"
        };
        _completion.Items.SetAutocompleteItems(_languageCore.CompletionWords.Concat(CompilerCore.GetRuntimeCompletionWords(_languageCore.Id)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        _projectTarget.Items.AddRange(["Windows", "Linux"]);
        _projectTarget.SelectedItem = "Windows";
        _projectTarget.SelectedIndexChanged += async (_, _) => await SaveProjectTargetAsync();
        _setupPage.SaveRequested += async (_, _) => await SaveProjectSetupAsync();
        _editor.KeyDown += (_, args) =>
        {
            if (args.Control && args.KeyCode == Keys.Space) { _completion.Show(true); args.Handled = true; }
        };
        ConfigureEditor();
        ConfigureGeneratedCEditor();
        Text = $"{Path.GetFileName(sourcePath)} — {LanguageName}";
        Width = 1200;
        Height = 820;
        MinimumSize = new Size(800, 600);
        _editor.TextChanged += (_, _) => { _dirty = true; UpdateTitle(); ApplySyntaxHighlighting(); UpdateCursorPosition(); };
        _editor.SelectionChanged += (_, _) => UpdateCursorPosition();
        _backupTimer.Tick += async (_, _) => await CreatePeriodicBackupAsync();
        _backupTimer.Start();
        Controls.Add(BuildLayout());
        Shown += async (_, _) =>
        {
            try
            {
                await LoadSourceAsync(sourcePath);
                if (!string.IsNullOrWhiteSpace(_sourcePath)) _ = _projectFiles.RefreshAsync(_lifetime.Token);
            }
            finally { _sourceReady.TrySetResult(); }
        };
        FormClosing += (_, _) => _lifetime.Cancel();
        FormClosed += (_, _) =>
        {
            _backupTimer.Stop();
            _backupTimer.Dispose();
            _completion.Dispose();
            _projectFiles.Dispose();
            _lifetime.Dispose();
        };
    }

    public void SaveProgram() => _ = SaveToPathAsync(_sourcePath ?? string.Empty);
    public void SaveProgramAs() => OpenSavePicker();
    public void CompileProgram() => _ = CompileAsync();
    public void TranspileProgram() => _ = TranspileAsync();
    public void RunCompiledProgram() => _ = RunCompiledAsync();

    private string LanguageName => _languageCore.Name;

    private async Task<string> ResolveProjectDirectoryAsync(CancellationToken cancellationToken)
    {
        string sourcePath = _sourcePath ?? throw new InvalidOperationException("Save this source into a project before browsing its files.");
        BasicCompilerSettings settings = await _settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        return _workspace.GetProjectDirectory(settings, Path.GetFileNameWithoutExtension(sourcePath), _extension);
    }

    private void OpenProjectFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        string fullPath = Path.GetFullPath(path);
        if (string.Equals(fullPath, _sourcePath, StringComparison.OrdinalIgnoreCase))
        {
            if (_pages is not null) _pages.SelectedIndex = 0;
            _editor.Focus();
            return;
        }
        if (MdiParent is MdiMainForm main) main.OpenProjectFile(fullPath);
    }

    private void ConfigureEditor()
    {
        _editor.Language = Language.Custom;
        _editor.Font = new Font("Consolas", 11F);
        _editor.BackColor = Color.FromArgb(30, 30, 30);
        _editor.ForeColor = Color.Gainsboro;
        _editor.LineNumberColor = Color.Gray;
        _editor.IndentBackColor = Color.FromArgb(40, 40, 40);
        _editor.SelectionColor = Color.FromArgb(70, 90, 130);
        _editor.AutoIndent = true;
        _editor.ShowLineNumbers = true;
    }

    private void ConfigureGeneratedCEditor()
    {
        _generatedC.Font = new Font("Consolas", 11F);
        _generatedC.BackColor = Color.FromArgb(30, 30, 30);
        _generatedC.ForeColor = Color.Gainsboro;
        _generatedC.LineNumberColor = Color.Gray;
        _generatedC.IndentBackColor = Color.FromArgb(40, 40, 40);
        _generatedC.SelectionColor = Color.FromArgb(70, 90, 130);
        LanguageEditorStyling.Apply(_generatedC, CompilerCore.GetLanguage(".c"), ignoreCase: false);
    }

    private void SetGeneratedC(string source)
    {
        _generatedC.Text = source;
        LanguageEditorStyling.Apply(_generatedC, CompilerCore.GetLanguage(".c"), ignoreCase: false);
    }

    private Control BuildLayout()
    {
        _pages = new TabControl { Dock = DockStyle.Fill, Name = "ProjectPages" };
        TabControl pages = _pages;
        var sourcePage = new TabPage("Source");
        var outputPage = new TabPage("Output");
        var generatedPage = new TabPage("Generated C");
        var projectFilesPage = new TabPage("Project Files");
        var aboutPage = new TabPage("About");
        sourcePage.Controls.Add(_editor);
        var outputPanel = new Panel { Dock = DockStyle.Fill };
        outputPanel.Controls.Add(_output);
        var outputCommands = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(4) };
        var copyOutput = new Button { Text = "Copy", AutoSize = true };
        copyOutput.Click += (_, _) => CopyBuildOutput();
        outputCommands.Controls.Add(copyOutput);
        outputPanel.Controls.Add(outputCommands);
        outputPage.Controls.Add(outputPanel);
        generatedPage.Controls.Add(_generatedC);
        projectFilesPage.Controls.Add(_projectFiles);
        aboutPage.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20),
            Text = _extension == ".c"
                ? "This document edits C11 source directly. F7 sends the C source through its language core and compiles it with Clang. Ctrl+Space opens language-core completion; syntax coloring and manuals come from the C core."
                : $"This document edits {_languageCore.Name} source. F7 translates its documented dialect to C11, then compiles the generated C with Clang. Unsupported syntax is reported with source line and column. Ctrl+Space opens language-core completion; open Help > Language References for the dialect manual."
        });
        pages.TabPages.AddRange([sourcePage, outputPage, generatedPage, _setupPage, _helpPage, projectFilesPage, aboutPage]);

        var commands = new ToolStrip { Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden };
        commands.Items.Add(new ToolStripButton("Save", null, (_, _) => SaveProgram()) { ToolTipText = "Save source" });
        commands.Items.Add(new ToolStripButton("Save As", null, (_, _) => SaveProgramAs()) { ToolTipText = "Save to another project name" });
        commands.Items.Add(new ToolStripLabel("Target:"));
        commands.Items.Add(_projectTarget);
        commands.Items.Add(new ToolStripButton("AI Help", null, (_, _) => OpenLanguageAssistant()) { ToolTipText = $"Ask AI for help using {_languageCore.Name} syntax" });
        if (_extension != ".c")
            commands.Items.Add(new ToolStripButton("AutoFix", null, async (_, _) => await AutoFixAsync()) { ToolTipText = "Ask AI to repair source-to-C translation errors; review before applying" });
        commands.Items.Add(new ToolStripButton("Generated C", null, async (_, _) => await GenerateCAsync()) { ToolTipText = "Generate and view the C source for this project" });
        commands.Items.Add(new ToolStripSeparator());
        commands.Items.Add(new ToolStripButton("Format", null, async (_, _) => await FormatSourceAsync()) { ToolTipText = "Apply basic language-aware indentation" });
        var formatOnSave = new ToolStripButton("Format on save") { CheckOnClick = true, ToolTipText = "Format the source whenever it is saved" };
        formatOnSave.CheckedChanged += (_, _) => _formatOnSave = formatOnSave.Checked;
        commands.Items.Add(formatOnSave);
        commands.Items.Add(new ToolStripSeparator());
        commands.Items.Add(new ToolStripButton("Transpile", null, async (_, _) => await TranspileAsync()) { ToolTipText = "Translate the current source to generated C without compiling it" });
        commands.Items.Add(new ToolStripButton("Compile (F7)", null, (_, _) => CompileProgram()) { ToolTipText = "Translate to C and compile the generated C" });
        commands.Items.Add(new ToolStripButton("Run compiled (F5)", null, (_, _) => RunCompiledProgram()) { ToolTipText = "Run the last compiled executable" });
        var status = new StatusStrip();
        status.Items.AddRange([_status, _cursorStatus, _pathStatus]);
        var layout = new Panel { Dock = DockStyle.Fill };
        layout.Controls.Add(pages);
        layout.Controls.Add(status);
        layout.Controls.Add(commands);
        return layout;
    }

    private async Task LoadSourceAsync(string path)
    {
        try
        {
            string fullPath = Path.GetFullPath(path);
            string managedPath = await _tasks.Enqueue($"Open {LanguageName} source", async context =>
            {
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string projectPath = _workspace.GetSourcePath(settings, Path.GetFileNameWithoutExtension(fullPath), _extension);
                return string.Equals(fullPath, projectPath, StringComparison.OrdinalIgnoreCase)
                    ? projectPath
                    : await _workspace.ImportSourceAsync(settings, fullPath, context.CancellationToken).ConfigureAwait(false);
            }, _lifetime.Token);
            string source = await _tasks.Enqueue($"Read {LanguageName} source", context =>
                File.ReadAllTextAsync(managedPath, context.CancellationToken), _lifetime.Token);
            _sourcePath = managedPath;
            SourcePathChanged?.Invoke(_sourcePath);
            _editor.Text = source;
            KatjeCompilerProjectConfiguration configuration = await _tasks.Enqueue("Load project build target", async context =>
            {
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                return await _workspace.LoadConfigurationAsync(settings, Path.GetFileNameWithoutExtension(managedPath), _extension, context.CancellationToken).ConfigureAwait(false);
            }, _lifetime.Token);
            _loadingTarget = true;
            _projectTarget.SelectedItem = configuration.TargetPlatform;
            _setupPage.Apply(configuration);
            _loadingTarget = false;
            _dirty = false;
            _pathStatus.Text = managedPath;
            UpdateTitle();
            SetStatus("Source loaded.");
        }
        catch (OperationCanceledException) { }
        catch (Exception exception)
        {
            SetStatus("Could not load source.");
            _report(exception, $"Open {LanguageName} source");
        }
    }

    private async Task<bool> SaveToPathAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) { OpenSavePicker(); return false; }
        string source = _editor.Text;
        bool formatOnSave = _formatOnSave;
        string targetPlatform = _projectTarget.SelectedItem as string ?? "Windows";
        KatjeCompilerProjectConfiguration configuration = _setupPage.CreateConfiguration(targetPlatform);
        try
        {
            string fullPath = Path.GetFullPath(path);
            if (!Path.GetExtension(fullPath).Equals(_extension, StringComparison.OrdinalIgnoreCase))
            {
                SetStatus($"This {LanguageName} document must be saved as {_extension}.");
                return false;
            }
            (string ManagedPath, string SavedSource) saved = await _tasks.Enqueue($"Save {LanguageName} source", async context =>
            {
                string content = formatOnSave ? CodeFormattingService.Format(source, _extension) : source;
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string projectName = Path.GetFileNameWithoutExtension(fullPath);
                string target = _workspace.GetSourcePath(settings, projectName, _extension);
                string projectDirectory = _workspace.GetProjectDirectory(settings, projectName, _extension);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                Directory.CreateDirectory(Path.Combine(projectDirectory, "obj"));
                BasicProjectWorkspaceService.EnsurePlatformBinaryDirectories(projectDirectory);
                Directory.CreateDirectory(Path.Combine(projectDirectory, "backups"));
                await _workspace.SaveConfigurationAsync(settings, projectName, _extension, configuration, context.CancellationToken).ConfigureAwait(false);
                if (File.Exists(target))
                {
                    string oldSource = await File.ReadAllTextAsync(target, context.CancellationToken).ConfigureAwait(false);
                    if (!string.Equals(oldSource, content, StringComparison.Ordinal))
                    {
                        string backup = await _workspace.CreateBackupAsync(target, oldSource, context.CancellationToken).ConfigureAwait(false);
                        context.AddMessage("System", $"Created pre-overwrite backup: {backup}");
                        await File.WriteAllTextAsync(target, content, context.CancellationToken).ConfigureAwait(false);
                    }
                }
                else
                {
                    await File.WriteAllTextAsync(target, content, context.CancellationToken).ConfigureAwait(false);
                }
                return (target, content);
            }, _lifetime.Token);
            bool unchanged = string.Equals(_editor.Text, source, StringComparison.Ordinal);
            if (unchanged && formatOnSave) _editor.Text = saved.SavedSource;
            _sourcePath = saved.ManagedPath;
            SourcePathChanged?.Invoke(_sourcePath);
            _pathStatus.Text = saved.ManagedPath;
            _dirty = !unchanged;
            UpdateTitle();
            SetStatus(unchanged ? "Source saved." : "Saved the previous revision; newer edits remain unsaved.");
            return unchanged;
        }
        catch (OperationCanceledException) { SetStatus("Save cancelled."); return false; }
        catch (Exception exception)
        {
            SetStatus("Could not save source.");
            _report(exception, $"Save {LanguageName} source");
            return false;
        }
    }

    private void OpenSavePicker()
    {
        var picker = new BasicSourcePickerDocument(path => _ = SaveToPathAsync(path), saveMode: true, preferredExtension: _extension) { MdiParent = MdiParent };
        picker.Show();
        picker.Activate();
    }

    private async Task FormatSourceAsync()
    {
        string source = _editor.Text;
        try
        {
            string formatted = await _tasks.Enqueue($"Format {LanguageName} source", context =>
            {
                context.AddMessage("System", "Applying basic language-aware indentation.");
                return Task.FromResult(CodeFormattingService.Format(source, _extension));
            }, _lifetime.Token);
            if (!string.Equals(_editor.Text, source, StringComparison.Ordinal))
            {
                SetStatus("Source changed while formatting; the result was discarded.");
                return;
            }
            if (formatted == source) { SetStatus("Source is already formatted."); return; }
            _editor.Text = formatted;
            _dirty = true;
            UpdateTitle();
            SetStatus("Source formatting applied.");
        }
        catch (OperationCanceledException) { SetStatus("Formatting cancelled."); }
        catch (Exception exception)
        {
            SetStatus("Formatting failed.");
            _report(exception, $"Format {LanguageName} source");
        }
    }

    private async Task TranspileAsync()
    {
        string? sourcePath = _sourcePath;
        if (string.IsNullOrWhiteSpace(sourcePath)) { SetStatus("Save a named project before transpiling."); return; }
        if (!await SaveToPathAsync(sourcePath)) return;
        string source = _editor.Text;
        sourcePath = _sourcePath;
        if (string.IsNullOrWhiteSpace(sourcePath)) return;
        try
        {
            string projectName = Path.GetFileNameWithoutExtension(sourcePath);
            SetStatus($"Queued {_languageCore.Name} to C transpilation...");
            (string GeneratedC, string CPath) result = await _tasks.Enqueue($"Transpile {_languageCore.Name} to C", async context =>
            {
                context.AddMessage("System", $"Translating {_languageCore.Name} source and composing its available runtime bindings; native compilation is skipped.");
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                KatjeCompilerProjectConfiguration project = await _workspace.LoadConfigurationAsync(settings, projectName, _extension, context.CancellationToken).ConfigureAwait(false);
                string sourceFile = _workspace.GetSourcePath(settings, projectName, _extension);
                string cPath = Path.Combine(_workspace.GetProjectDirectory(settings, projectName, _extension), "src", projectName + ".generated.c");
                string generatedC = CompilerCore.TranslateToC(_extension, source);
                RuntimeCoreBuildPlan runtimePlan = CompilerCore.CreateRuntimeBuildPlan(project, _extension);
                generatedC = CompilerCore.ComposeCSource(generatedC, runtimePlan, project,
                    optimizeGeneratedC: !_extension.Equals(".c", StringComparison.OrdinalIgnoreCase));
                generatedC = CodeFormattingService.AddSourceFileComment(generatedC, sourceFile);
                generatedC = CodeFormattingService.Format(generatedC, ".c");
                await WriteSourceForBuildAsync(sourceFile, source, context.CancellationToken).ConfigureAwait(false);
                await WriteSourceForBuildAsync(cPath, generatedC, context.CancellationToken).ConfigureAwait(false);
                context.AddMessage("System", $"Generated C source: {cPath}");
                return (generatedC, cPath);
            }, _lifetime.Token);
            if (!string.Equals(_editor.Text, source, StringComparison.Ordinal))
            {
                SetStatus("Source changed while transpilation was running; the generated preview was discarded.");
                return;
            }
            SetGeneratedC(result.GeneratedC);
            if (_pages?.TabPages.Cast<TabPage>().FirstOrDefault(page => page.Text == "Generated C") is TabPage generatedPage)
                _pages.SelectedTab = generatedPage;
            SetStatus($"Transpilation succeeded; generated C saved to {result.CPath}. No native compilation was run.");
        }
        catch (OperationCanceledException) { SetStatus("Transpilation cancelled."); }
        catch (LanguageSyntaxException exception)
        {
            SetBuildOutput($"{LanguageName} error at line {exception.Diagnostic.Line}, column {exception.Diagnostic.Column}: {exception.Diagnostic.Message}");
            SetStatus("Source translation failed; see Output.");
        }
        catch (Exception exception)
        {
            SetBuildOutput($"Transpilation failed: {exception.Message}");
            SetStatus("Transpilation failed.");
            _report(exception, $"Transpile {LanguageName} source to C");
        }
    }

    private async Task<bool> CompileAsync()
    {
        string? sourcePath = _sourcePath;
        if (string.IsNullOrWhiteSpace(sourcePath)) { SetStatus("Save a named project before compiling."); return false; }
        if (!await SaveToPathAsync(sourcePath)) return false;
        string source = _editor.Text;
        sourcePath = _sourcePath;
        if (string.IsNullOrWhiteSpace(sourcePath)) { SetStatus("Save a named project before compiling."); return false; }
        try
        {
            SetBuildOutput($"Building {LanguageName} project...{Environment.NewLine}");
            if (_pages?.TabPages.Cast<TabPage>().FirstOrDefault(page => page.Text == "Output") is TabPage outputPage)
                _pages.SelectedTab = outputPage;
            SetStatus("Queued translation and C compilation...");
            string projectName = Path.GetFileNameWithoutExtension(sourcePath);
            BuildArtifact artifact = await _tasks.Enqueue($"Build {LanguageName} project", async context =>
            {
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                KatjeCompilerProjectConfiguration project = await _workspace.LoadConfigurationAsync(settings, projectName, _extension, context.CancellationToken).ConfigureAwait(false);
                bool useWsl = project.TargetPlatform == "Linux";
                if (useWsl && string.IsNullOrWhiteSpace(settings.WslDistribution))
                    throw new InvalidOperationException("This project targets Linux, but no WSL distribution is selected. Choose one in Compiler & Language Settings.");
                string projectDirectory = _workspace.GetProjectDirectory(settings, projectName, _extension);
                string sourceFile = _workspace.GetSourcePath(settings, projectName, _extension);
                string cPath = Path.Combine(projectDirectory, "src", projectName + ".generated.c");
                string generatedC = CompilerCore.TranslateToC(_extension, source);
                RuntimeCoreBuildPlan runtimePlan = CompilerCore.CreateRuntimeBuildPlan(project, _extension);
                generatedC = CompilerCore.ComposeCSource(generatedC, runtimePlan, project,
                    optimizeGeneratedC: !_extension.Equals(".c", StringComparison.OrdinalIgnoreCase));
                bool usesSqlite = generatedC.Contains("#include \"sqlite3.h\"", StringComparison.Ordinal);
                if (usesSqlite)
                    await CompilerCore.PrepareRuntimeDependenciesAsync(project, Path.GetDirectoryName(cPath)!, context.CancellationToken).ConfigureAwait(false);
                generatedC = CodeFormattingService.AddSourceFileComment(generatedC, sourceFile);
                generatedC = CodeFormattingService.Format(generatedC, ".c");
                await WriteSourceForBuildAsync(sourceFile, source, context.CancellationToken).ConfigureAwait(false);
                await WriteSourceForBuildAsync(cPath, generatedC, context.CancellationToken).ConfigureAwait(false);
                var compiler = new ClangCompilerDriver(useWsl ? settings.WslCompilerPath : settings.CompilerPath,
                    useWsl ? null : settings.TargetTriple, useWsl ? null : settings.Sysroot,
                    NativeLibraryDefaults.Sdl2PathForTarget(settings.Sdl2IncludeDirectory, useWsl),
                    NativeLibraryDefaults.Sdl2PathForTarget(settings.Sdl2LibraryDirectory, useWsl),
                    useWsl ? settings.WslDistribution : null);
                string binaryDirectory = Path.Combine(projectDirectory, "bin", project.TargetPlatform);
                BasicProjectWorkspaceService.EnsurePlatformBinaryDirectories(projectDirectory);
                Directory.CreateDirectory(binaryDirectory);
                string output = Path.Combine(binaryDirectory, projectName + compiler.ExecutableExtension);
                string objectPath = Path.Combine(projectDirectory, "obj", projectName + (useWsl ? ".o" : ".obj"));
                context.AddMessage("System", $"{_languageCore.Name} core produced C11; compiling for {project.TargetPlatform} with {compiler.Executable}.");
                bool usesGraphics = generatedC.Contains("#include <SDL2/SDL.h>", StringComparison.Ordinal);
                ClangCompilationResult compilation = await compiler.CompileAsync(cPath, output, usesGraphics, context.CancellationToken, objectPath, usesSqlite,
                    outputReceived: StreamCompilerOutput).ConfigureAwait(false);
                ClangCompilationResult? assembly = null;
                string assemblyPath = Path.ChangeExtension(cPath, ".s");
                if (compilation.Succeeded && !compiler.UsesMsvc)
                {
                    context.AddMessage("System", $"Generating Clang assembly output: {assemblyPath}");
                    assembly = await compiler.GenerateAssemblyAsync(cPath, assemblyPath, usesGraphics,
                        context.CancellationToken, usesSqlite, StreamCompilerOutput).ConfigureAwait(false);
                    context.AddMessage(assembly.Succeeded ? "System" : "Error", assembly.Succeeded
                        ? $"Assembly generated: {assemblyPath}{(usesSqlite ? $" and {Path.ChangeExtension(assemblyPath, ".sqlite.s")}" : string.Empty)}"
                        : $"Assembly generation failed with exit code {assembly.ExitCode}. {assembly.StandardError}");
                }
                Match sourceWarning = Regex.Match(generatedC, @"/\* KATJE_WARNING: (?<message>.*?) \*/", RegexOptions.CultureInvariant);
                return new BuildArtifact(compilation, assembly, usesSqlite && assembly is { Succeeded: true }
                    ? Path.ChangeExtension(assemblyPath, ".sqlite.s") : null, compiler.UsesMsvc, generatedC,
                    sourceWarning.Success ? sourceWarning.Groups["message"].Value : null);
            }, _lifetime.Token);
            SetGeneratedC(artifact.GeneratedC);
            DisplayBuildResult(artifact.Compilation.Succeeded, artifact.Compilation.ExitCode, artifact.Compilation.StandardOutput,
                artifact.Compilation.StandardError, artifact.Compilation.ExecutablePath, source, artifact.SourceWarning,
                artifact.Assembly, artifact.SqliteAssemblyPath, artifact.AssemblyUnsupported);
            return artifact.Compilation.Succeeded;
        }
        catch (OperationCanceledException) { SetStatus("Compilation cancelled."); return false; }
        catch (LanguageSyntaxException exception)
        {
            string message = $"{_languageCore.Name} error at line {exception.Diagnostic.Line}, column {exception.Diagnostic.Column}: {exception.Diagnostic.Message}";
            SetBuildOutput(message);
            ShowCompilerErrors($"{LanguageName} source errors", string.Empty, message,
                [new CompilerDiagnostic("Error", _sourcePath ?? string.Empty, exception.Diagnostic.Line, exception.Diagnostic.Column, exception.Diagnostic.Message)], generatedCode: false);
            SetStatus("Source translation reported an error.");
            return false;
        }
        catch (Exception exception)
        {
            SetBuildOutput($"Build failed: {exception.Message}");
            SetStatus("Compilation failed.");
            _report(exception, $"Compile {LanguageName} source");
            return false;
        }
    }

    private async Task WriteSourceForBuildAsync(string targetPath, string source, CancellationToken cancellationToken)
    {
        if (File.Exists(targetPath))
        {
            string previous = await File.ReadAllTextAsync(targetPath, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(previous, source, StringComparison.Ordinal))
            {
                string backup = await _workspace.CreateBackupAsync(targetPath, previous, cancellationToken).ConfigureAwait(false);
                SetStatus($"Created pre-build backup: {Path.GetFileName(backup)}");
            }
        }
        await File.WriteAllTextAsync(targetPath, source, cancellationToken).ConfigureAwait(false);
    }

    private async Task RunCompiledAsync()
    {
        string? sourcePath = _sourcePath;
        if (string.IsNullOrWhiteSpace(sourcePath)) { SetStatus("Save and compile a named project first."); return; }
        if (MdiParent is not MdiMainForm main) { SetStatus("The interactive terminal requires the main workspace."); return; }
        if (main.IsProjectRunActive(sourcePath)) return;
        if (!await SaveToPathAsync(sourcePath)) return;
        sourcePath = _sourcePath;
        if (string.IsNullOrWhiteSpace(sourcePath)) return;
        string name = Path.GetFileNameWithoutExtension(sourcePath);
        try
        {
            bool needsBuild = await _tasks.Enqueue($"Check {LanguageName} executable freshness", async context =>
            {
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                KatjeCompilerProjectConfiguration project = await _workspace.LoadConfigurationAsync(settings, name, _extension, context.CancellationToken).ConfigureAwait(false);
                bool useWsl = project.TargetPlatform == "Linux";
                string directory = _workspace.GetProjectDirectory(settings, name, _extension);
                string executable = Path.Combine(directory, "bin", project.TargetPlatform, name + (useWsl ? "" : ".exe"));
                if (!File.Exists(executable))
                {
                    string legacyExecutable = Path.Combine(directory, "bin", name + (useWsl ? "" : ".exe"));
                    if (File.Exists(legacyExecutable)) executable = legacyExecutable;
                    else return true;
                }
                return File.GetLastWriteTimeUtc(sourcePath) > File.GetLastWriteTimeUtc(executable);
            }, _lifetime.Token);
            if (needsBuild)
            {
                SetStatus("Source is newer than the executable; compiling before running...");
                if (!await CompileAsync())
                {
                    SetStatus("Run cancelled because the latest source did not compile.");
                    return;
                }
            }
        }
        catch (OperationCanceledException) { SetStatus("Run cancelled."); return; }
        catch (Exception exception)
        {
            SetStatus("Could not check whether the executable is up to date.");
            _report(exception, $"Check {LanguageName} executable freshness");
            return;
        }
        if (_dirty)
        {
            SetStatus("Source changed while checking or compiling; save and run again.");
            return;
        }
        IDisposable? runReservation = main.TryReserveProjectRun(sourcePath, running => SetStatus(running ? "Running" : "Program finished."));
        if (runReservation is null) return;
        try
        {
            main.OpenCompiledProgramTerminal($"{LanguageName}: {name}", $"Run compiled {LanguageName} project", async cancellationToken =>
            {
                BasicCompilerSettings settings = await _settings.LoadAsync(cancellationToken).ConfigureAwait(false);
                KatjeCompilerProjectConfiguration project = await _workspace.LoadConfigurationAsync(settings, name, _extension, cancellationToken).ConfigureAwait(false);
                bool useWsl = project.TargetPlatform == "Linux";
                if (useWsl && string.IsNullOrWhiteSpace(settings.WslDistribution))
                    throw new InvalidOperationException("This project targets Linux, but no WSL distribution is selected. Choose one in Compiler & Language Settings.");
                string directory = _workspace.GetProjectDirectory(settings, name, _extension);
                string executable = Path.Combine(directory, "bin", project.TargetPlatform, name + (useWsl ? "" : ".exe"));
                if (!File.Exists(executable))
                {
                    string legacyExecutable = Path.Combine(directory, "bin", name + (useWsl ? "" : ".exe"));
                    if (File.Exists(legacyExecutable)) executable = legacyExecutable;
                    else throw new FileNotFoundException("Compile the project first; its executable was not found.", executable);
                }
                return useWsl
                    ? WslDistributionService.CreateStartInfo(settings.WslDistribution, executable, [], Path.GetDirectoryName(executable))
                    : new ProcessStartInfo(executable) { WorkingDirectory = Path.GetDirectoryName(executable)! };
            }, _report, runReservation);
            runReservation = null;
            }
            finally
            {
                runReservation?.Dispose();
            }
    }

    private void ApplySyntaxHighlighting() => LanguageEditorStyling.Apply(_editor, _languageCore, _extension != ".c");

    private void UpdateCursorPosition()
    {
        if (IsDisposed || Disposing) return;
        Place caret = _editor.Selection.Start;
        _cursorStatus.Text = $"Position (X,Y): ({caret.iChar + 1},{caret.iLine + 1})";
    }

    private void ShowCompilerErrors(string title, string standardOutput, string standardError,
        IEnumerable<CompilerDiagnostic>? diagnostics = null, bool generatedCode = true)
    {
        var document = new CompilerErrorsDocument(title, standardOutput, standardError,
            diagnostic => NavigateToDiagnostic(diagnostic, generatedCode), diagnostics) { MdiParent = MdiParent };
        document.Show();
        document.Activate();
    }

    private void NavigateToDiagnostic(CompilerDiagnostic diagnostic, bool generatedCode)
    {
        Control editor = _editor;
        if (generatedCode && _extension != ".c")
        {
            editor = _generatedC;
            if (_pages?.TabPages.Cast<TabPage>().FirstOrDefault(page => page.Text == "Generated C") is TabPage generatedPage)
                _pages.SelectedTab = generatedPage;
        }
        SelectEditorLine(editor, diagnostic.Line);
    }

    private static void SelectEditorLine(Control editor, int line)
    {
        if (editor is FastColoredTextBox fastEditor)
        {
            if (line < 1 || line > fastEditor.LinesCount) return;
            fastEditor.SetSelectedLine(line - 1);
            fastEditor.DoRangeVisible(fastEditor.Selection);
            fastEditor.Focus();
        }
        else if (editor is RichTextBox textEditor && line > 0 && line <= textEditor.Lines.Length)
        {
            int start = textEditor.GetFirstCharIndexFromLine(line - 1);
            if (start < 0) return;
            textEditor.SelectionStart = start;
            textEditor.SelectionLength = Math.Max(1, textEditor.Lines[line - 1].Length);
            textEditor.ScrollToCaret();
            textEditor.Focus();
        }
    }

    private async Task SaveProjectSetupAsync()
    {
        if (string.IsNullOrWhiteSpace(_sourcePath) || _projectTarget.SelectedItem is not string target) return;
        await SaveProjectConfigurationAsync(_workspace.GetProjectName(_sourcePath), _setupPage.CreateConfiguration(target));
    }

    private async Task SaveProjectTargetAsync()
    {
        if (_loadingTarget || string.IsNullOrWhiteSpace(_sourcePath) || _projectTarget.SelectedItem is not string target) return;
        await SaveProjectConfigurationAsync(_workspace.GetProjectName(_sourcePath), _setupPage.CreateConfiguration(target));
    }

    private async Task SaveProjectConfigurationAsync(string projectName, KatjeCompilerProjectConfiguration configuration)
    {
        try
        {
            await _tasks.Enqueue("Save project setup", async context =>
            {
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                await _workspace.SaveConfigurationAsync(settings, projectName, _extension, configuration, context.CancellationToken).ConfigureAwait(false);
                return true;
            }, _lifetime.Token);
            SetStatus("Project setup saved.");
        }
        catch (OperationCanceledException) { }
        catch (Exception exception) { _report(exception, "Save project build target"); }
    }

    private void OpenLanguageAssistant()
    {
        string source = _editor.Text;
        if (MdiParent is MdiMainForm main) main.OpenLanguageAssistant(_languageCore, source, _sourcePath, code => ApplyAiCode(code, source));
    }

    private async Task AutoFixAsync()
    {
        if (_extension == ".c") return;
        string source = _editor.Text;
        if (string.IsNullOrWhiteSpace(_sourcePath)) { SetStatus("Save this project before using AutoFix."); return; }
        try
        {
            string? conversionError = await _tasks.Enqueue($"Check {_languageCore.Name} source conversion for AutoFix", context =>
            {
                context.AddMessage("System", $"Checking {_languageCore.Name} source-to-C translation before requesting a repair.");
                try
                {
                    _ = CompilerCore.TranslateToC(_extension, source);
                    return Task.FromResult<string?>(null);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    context.AddMessage("Error", exception.Message);
                    return Task.FromResult<string?>(exception.Message);
                }
            }, _lifetime.Token);
            if (!string.Equals(_editor.Text, source, StringComparison.Ordinal))
            {
                SetStatus("Source changed while conversion was checked; AutoFix was cancelled.");
                return;
            }
            if (conversionError is null)
            {
                SetStatus("Source-to-C conversion succeeded; AutoFix only addresses translation errors.");
                return;
            }
            string prompt = $"AutoFix request: Repair only the source-to-C conversion error shown below. Return a complete corrected {_languageCore.Name} source file, preserve intended behavior, and use only syntax supported by this language's manual. Do not repair native C compilation or linker errors.\r\n\r\nSOURCE-TO-C CONVERSION ERROR:\r\n{conversionError}";
            if (MdiParent is MdiMainForm main)
                main.OpenLanguageAssistant(_languageCore, source, _sourcePath, code => ApplyAiCode(code, source), prompt,
                    submitInitialPrompt: true, validateSourceTranslation: true);
        }
        catch (OperationCanceledException) { SetStatus("AutoFix cancelled."); }
        catch (Exception exception)
        {
            SetStatus("AutoFix could not inspect the source conversion.");
            _report(exception, $"Check {_languageCore.Name} source conversion for AutoFix");
        }
    }

    public bool ApplyAiCode(string code, string sourceAtRequest)
    {
        if (IsDisposed || Disposing) return false;
        if (!string.Equals(_editor.Text, sourceAtRequest, StringComparison.Ordinal))
        {
            SetStatus("Source changed after the AI request started. Reopen AI Help to review a response based on the latest source.");
            return false;
        }
        _editor.Text = code;
        _dirty = true;
        UpdateTitle();
        SetStatus("Approved AI code placed in the editor. Save the source file to keep it.");
        return true;
    }

    private async Task GenerateCAsync()
    {
        string source = _editor.Text;
        string? sourcePath = _sourcePath;
        if (string.IsNullOrWhiteSpace(sourcePath)) { SetStatus("Save a named project before generating C."); return; }
        try
        {
            SetStatus("Queued C source generation...");
            string projectName = Path.GetFileNameWithoutExtension(sourcePath);
            string generated = await _tasks.Enqueue($"Generate {_languageCore.Name} C source", async context =>
            {
                context.AddMessage("System", $"Translating {_languageCore.Name} source and composing its available runtime bindings.");
                BasicCompilerSettings settings = await _settings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                KatjeCompilerProjectConfiguration project = await _workspace.LoadConfigurationAsync(settings, projectName, _extension, context.CancellationToken).ConfigureAwait(false);
                string translated = CompilerCore.TranslateToC(_extension, source);
                RuntimeCoreBuildPlan runtimePlan = CompilerCore.CreateRuntimeBuildPlan(project, _extension);
                return CodeFormattingService.Format(CompilerCore.ComposeCSource(translated, runtimePlan, project), ".c");
            }, _lifetime.Token);
            if (!string.Equals(_editor.Text, source, StringComparison.Ordinal))
            {
                SetStatus("Source changed while C was being generated; the preview was discarded.");
                return;
            }
            SetGeneratedC(generated);
            if (_pages?.TabPages.Cast<TabPage>().FirstOrDefault(page => page.Text == "Generated C") is TabPage generatedPage)
                _pages.SelectedTab = generatedPage;
            SetStatus("Generated C source is ready.");
        }
        catch (OperationCanceledException) { SetStatus("C source generation cancelled."); }
        catch (LanguageSyntaxException exception)
        {
            SetBuildOutput($"{LanguageName} error at line {exception.Diagnostic.Line}, column {exception.Diagnostic.Column}: {exception.Diagnostic.Message}");
            SetStatus("Source translation failed; see Output.");
        }
        catch (Exception exception)
        {
            SetBuildOutput($"C source generation failed: {exception.Message}");
            SetStatus("C source generation failed.");
            _report(exception, $"Generate {LanguageName} C source");
        }
    }

    private void DisplayBuildResult(bool succeeded, int exitCode, string stdout, string stderr, string executable, string builtSource,
        string? sourceWarning, ClangCompilationResult? assembly, string? sqliteAssemblyPath, bool assemblyUnsupported)
    {
        int compilerWarningCount = CountCompilerWarnings(stdout, stderr);
        int warningCount = compilerWarningCount + (sourceWarning is null ? 0 : 1);
        string heading = succeeded
            ? warningCount == 0 ? "Build succeeded" : $"Build succeeded with {warningCount} warning(s)"
            : $"Build failed (exit code {exitCode})";
        var output = new StringBuilder($"{heading}: {executable}{Environment.NewLine}");
        if (assembly is { Succeeded: true })
        {
            output.AppendLine($"Assembly output: {assembly.ExecutablePath}");
            if (sqliteAssemblyPath is not null) output.AppendLine($"SQLite assembly output: {sqliteAssemblyPath}");
            output.Append(assembly.StandardOutput).Append(assembly.StandardError);
        }
        else if (assembly is not null)
        {
            output.AppendLine($"Assembly generation failed (exit code {assembly.ExitCode}).");
            output.Append(assembly.StandardOutput).Append(assembly.StandardError);
        }
        else if (assemblyUnsupported) output.AppendLine("Assembly output unavailable: select Clang; cl.exe does not produce this assembly listing.");
        if (sourceWarning is not null) output.AppendLine($"WARNING: {sourceWarning}");
        output.Append(stdout).Append(stderr);
        SetBuildOutput(output.ToString());
        SetStatus(succeeded
            ? assembly is { Succeeded: false } ? "Build succeeded, but assembly generation failed; review Output."
            : assemblyUnsupported ? "Build succeeded; select Clang to generate assembly output."
            : warningCount == 0 ? "Build succeeded; assembly output generated."
            : $"Build succeeded with {warningCount} warning(s); review Output."
            : "Compiler reported errors.");
        if (succeeded && string.Equals(_editor.Text, builtSource, StringComparison.Ordinal)) { _dirty = false; UpdateTitle(); }
        if (!succeeded || warningCount > 0 || assembly is { Succeeded: false })
        {
            IEnumerable<CompilerDiagnostic>? sourceDiagnostics = sourceWarning is null
                ? null
                : [new CompilerDiagnostic("Warning", string.Empty, 0, 0, sourceWarning)];
            string diagnosticsOutput = assembly is { Succeeded: false }
                ? $"{stdout}{Environment.NewLine}{stderr}{Environment.NewLine}{assembly.StandardOutput}{assembly.StandardError}"
                : stdout;
            ShowCompilerErrors(succeeded ? $"{LanguageName} build diagnostics" : $"{LanguageName} compiler errors",
                diagnosticsOutput, stderr, sourceDiagnostics, generatedCode: _extension != ".c");
        }
    }

    private void SetBuildOutput(string text)
    {
        _output.Text = text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Replace("\n", Environment.NewLine, StringComparison.Ordinal);
        _output.SelectAll();
        _output.SelectionColor = _output.ForeColor;
        _output.SelectionBackColor = _output.BackColor;
        MatchCollection diagnostics = Regex.Matches(_output.Text,
            @"(?im)^.*\b(?<severity>fatal\s+error|error|warning|failed|failure)\b.*$", RegexOptions.CultureInvariant);
        foreach (Match match in diagnostics)
        {
            _output.Select(match.Index, match.Length);
            bool isWarning = match.Groups["severity"].Value.Equals("warning", StringComparison.OrdinalIgnoreCase);
            _output.SelectionColor = isWarning ? Color.DarkGoldenrod : Color.DarkRed;
            _output.SelectionBackColor = isWarning ? Color.LemonChiffon : Color.MistyRose;
        }
        _output.Select(0, 0);
        if (diagnostics.Count > 0 && _pages is not null)
            _pages.SelectedTab = _pages.TabPages.Cast<TabPage>().FirstOrDefault(page => page.Text == "Output") ?? _pages.SelectedTab;
    }

    private void StreamCompilerOutput(string text)
    {
        if (IsDisposed || Disposing) return;
        if (InvokeRequired)
        {
            try { Invoke(() => StreamCompilerOutput(text)); }
            catch (InvalidOperationException) when (IsDisposed || Disposing) { }
            return;
        }
        _output.AppendText(text);
        _output.SelectionStart = _output.TextLength;
        _output.ScrollToCaret();
    }

    private void CopyBuildOutput()
    {
        if (_output.TextLength == 0) return;
        try { Clipboard.SetText(_output.Text); }
        catch (Exception exception) when (exception is ExternalException or ThreadStateException)
        {
            _report(exception, "Copy compiler output to clipboard");
        }
    }

    private static int CountCompilerWarnings(string standardOutput, string standardError)
    {
        string[] lines = $"{standardOutput}{Environment.NewLine}{standardError}"
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        int diagnosticCount = lines.Count(line => Regex.IsMatch(line,
            @"\bwarning(?:\s+[A-Z]+\d+)?\s*:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
        if (diagnosticCount > 0) return diagnosticCount;
        Match summary = Regex.Match(string.Join(Environment.NewLine, lines),
            @"(?im)^\s*(?<count>\d+)\s+warnings?\s+generated\.?\s*$", RegexOptions.CultureInvariant);
        return summary.Success && int.TryParse(summary.Groups["count"].Value, NumberStyles.None,
            CultureInfo.InvariantCulture, out int count) ? count : 0;
    }

    private async Task CreatePeriodicBackupAsync()
    {
        if (!_dirty || _backupInProgress || string.IsNullOrWhiteSpace(_sourcePath) || IsDisposed || Disposing) return;
        _backupInProgress = true;
        string content = _editor.Text;
        string path = _sourcePath;
        try
        {
            string backup = await _tasks.Enqueue($"Back up unsaved {LanguageName} source", async context =>
            {
                string file = await _workspace.CreateBackupAsync(path, content, context.CancellationToken).ConfigureAwait(false);
                context.AddMessage("System", $"Created source backup: {file}");
                return file;
            }, _lifetime.Token);
            SetStatus($"Automatic backup created: {Path.GetFileName(backup)}");
        }
        catch (OperationCanceledException) { }
        catch (Exception exception) { _report(exception, $"Back up unsaved {LanguageName} source"); }
        finally { _backupInProgress = false; }
    }

    private void SetStatus(string text)
    {
        if (IsDisposed || Disposing) return;
        if (InvokeRequired) { try { BeginInvoke(() => SetStatus(text)); } catch (InvalidOperationException) { } return; }
        _status.Text = text;
    }

    private void UpdateTitle() => Text = $"{Path.GetFileName(_sourcePath)} — {LanguageName}{(_dirty ? " *" : string.Empty)}";
}
