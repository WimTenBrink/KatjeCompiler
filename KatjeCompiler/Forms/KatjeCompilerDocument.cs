namespace KatjeCompiler.Forms;

public sealed class KatjeCompilerDocument : Form
{
    private readonly AiTaskQueueService _tasks;
    private readonly BasicCompilerSettingsService _compilerSettings;
    private readonly BasicProjectWorkspaceService _workspace = new();
    private readonly ILanguageCore _languageCore = CompilerCore.GetLanguage(".bas");
    private readonly ToolStripComboBox _projectTarget = new() { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = 100 };
    private readonly ProjectSetupPage _setupPage = new();
    private readonly ProjectHelpPage _helpPage;
    private readonly ProjectFilesPage _projectFiles;
    private TabControl? _workspaceTabs;
    private readonly System.Windows.Forms.Timer _backupTimer = new() { Interval = 300_000 };
    private readonly Action<Exception, string> _report;
    private readonly Action<string> _setMainStatus;
    private readonly FastColoredTextBox _editor = new() { Dock = DockStyle.Fill, WordWrap = false, ShowLineNumbers = true };
    private readonly AutocompleteMenu _completion;
    private readonly FastColoredTextBox _generated = new() { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false, ShowLineNumbers = true };
    private readonly RichTextBox _output = new() { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = true, Font = new Font("Consolas", 10F) };
    private readonly RichTextBox _buildOutput = new() { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = true, Font = new Font("Consolas", 10F) };
    private readonly DataGridView _variables = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        MultiSelect = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        RowHeadersVisible = false
    };
    private readonly PictureBox _graphics = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Black };
    private readonly ToolStripStatusLabel _documentStatus = new("Ready") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripStatusLabel _cursorStatus = new("Position (X,Y): (1,1)");
    private readonly ToolStripStatusLabel _sourceStatus = new("Untitled.bas");
    private BasicInterpreter? _interpreter;
    private string? _sourcePath;
    private readonly TaskCompletionSource _sourceReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _dirty;
    private bool _backupInProgress;
    private bool _loadingTarget;
    private CancellationTokenSource? _documentLifetime;
    private TaskCompletionSource<string>? _pendingInput;

    private sealed record BasicBuildArtifact(ClangCompilationResult Compilation, ClangCompilationResult? Assembly,
        string? SqliteAssemblyPath, bool AssemblyUnsupported);

    public KatjeCompilerDocument(string? sourcePath, Action<Exception, string> report, Action<string> setMainStatus, AiTaskQueueService tasks, BasicCompilerSettingsService compilerSettings)
    {
        _sourcePath = sourcePath;
        _report = report;
        _setMainStatus = setMainStatus;
        _tasks = tasks;
        _compilerSettings = compilerSettings;
        _documentLifetime = new CancellationTokenSource();
        _helpPage = new ProjectHelpPage(_languageCore, _tasks, _documentLifetime.Token);
        _projectFiles = new ProjectFilesPage(_tasks, ResolveProjectDirectoryAsync, OpenProjectFile, _report);
        _projectTarget.Items.AddRange(["Windows", "Linux"]);
        _projectTarget.SelectedItem = "Windows";
        _projectTarget.SelectedIndexChanged += async (_, _) => await SaveProjectTargetAsync();
        _setupPage.SaveRequested += async (_, _) => await SaveProjectTargetAsync();
        Text = string.IsNullOrWhiteSpace(sourcePath) ? "Untitled BASIC Program" : Path.GetFileName(sourcePath);
        Width = 1200;
        Height = 820;
        MinimumSize = new Size(800, 600);
        ConfigureEditor(_editor, readOnly: false);
        ConfigureEditor(_generated, readOnly: true);
        _completion = new AutocompleteMenu(_editor) { MinFragmentLength = 1, SearchPattern = @"[\w$]+" };
        _completion.Items.SetAutocompleteItems(_languageCore.CompletionWords.Concat(CompilerCore.GetRuntimeCompletionWords(_languageCore.Id)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        _editor.KeyDown += (_, args) =>
        {
            if (args.Control && args.KeyCode == Keys.Space) { _completion.Show(true); args.Handled = true; }
        };
        _variables.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Variable", SortMode = DataGridViewColumnSortMode.Automatic });
        _variables.Columns.Add(new DataGridViewTextBoxColumn { Name = "Value", HeaderText = "Current value", SortMode = DataGridViewColumnSortMode.Automatic });
        _editor.TextChanged += (_, _) => { _dirty = true; UpdateTitle(); ApplySyntaxHighlighting(); UpdateCursorPosition(); };
        _editor.SelectionChanged += (_, _) => UpdateCursorPosition();
        _backupTimer.Tick += async (_, _) => await CreatePeriodicBackupAsync();
        _backupTimer.Start();
        Controls.Add(BuildDocumentLayout());
        Shown += async (_, _) =>
        {
            try
            {
                if (Controls.Find("VariableWatchSplit", true).FirstOrDefault() is SplitContainer split) ClampSplitterDistance(split, 0.68);
                if (!string.IsNullOrWhiteSpace(_sourcePath))
                {
                    await LoadSourceAsync(_sourcePath, _documentLifetime.Token);
                    if (!string.IsNullOrWhiteSpace(_sourcePath)) _ = _projectFiles.RefreshAsync(_documentLifetime.Token);
                }
            }
            finally { _sourceReady.TrySetResult(); }
        };
        FormClosing += (_, _) => _documentLifetime?.Cancel();
        FormClosed += async (_, _) =>
        {
            _pendingInput?.TrySetCanceled();
            _backupTimer.Stop();
            _backupTimer.Dispose();
            _completion.Dispose();
            _projectFiles.Dispose();
            _documentLifetime?.Dispose();
            _documentLifetime = null;
            if (_interpreter is not null) await _interpreter.DisposeAsync();
            _graphics.Image?.Dispose();
        };
    }

    public string? SourcePath => _sourcePath;
    public Task SourceReady => _sourceReady.Task;
    public bool IsProjectFilesPageActive => _workspaceTabs?.SelectedTab?.Text == "Project Files";
    public Task RefreshProjectFilesAsync() => _projectFiles.RefreshAsync(_documentLifetime?.Token ?? CancellationToken.None);
    public event Action<string?>? SourcePathChanged;

    public async Task TranspileAsync()
    {
        string? sourcePath = _sourcePath;
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            SetStatus("Create or save a named project before transpiling.");
            AppendOutput("Save the program into a named project before transpiling.");
            return;
        }
        if (!await SaveToPathAsync(sourcePath)) return;
        string source = ReadSource();
        sourcePath = _sourcePath;
        if (string.IsNullOrWhiteSpace(sourcePath)) return;
        try
        {
            SetStatus("Queued BASIC-to-C transpilation...");
            (string CSource, string CPath) result = await _tasks.Enqueue("Transpile KatjeCompiler BASIC to C", async context =>
            {
                context.AddMessage("System", "Parsing BASIC, resolving available runtime bindings, and emitting standalone C11; native compilation is skipped.");
                BasicCompilerSettings settings = await _compilerSettings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string projectName = _workspace.GetProjectName(sourcePath);
                KatjeCompilerProjectConfiguration project = await _workspace.LoadConfigurationAsync(settings, projectName, context.CancellationToken).ConfigureAwait(false);
                string cSource = ApplyBasicGraphicsResolution(CompilerCore.TranslateToC(".bas", source), project);
                RuntimeCoreBuildPlan runtimePlan = CompilerCore.CreateRuntimeBuildPlan(project, ".bas");
                cSource = CompilerCore.ComposeCSource(cSource, runtimePlan, project);
                cSource = CodeFormattingService.AddSourceFileComment(cSource, sourcePath);
                cSource = CodeFormattingService.Format(cSource, ".c");
                string cPath = Path.Combine(_workspace.GetProjectDirectory(settings, projectName), "src", projectName + ".c");
                Directory.CreateDirectory(Path.GetDirectoryName(cPath)!);
                await File.WriteAllTextAsync(cPath, cSource, context.CancellationToken).ConfigureAwait(false);
                context.AddMessage("System", $"Generated C source: {cPath}");
                return (cSource, cPath);
            }, _documentLifetime?.Token ?? CancellationToken.None);
            if (!string.Equals(ReadSource(), source, StringComparison.Ordinal))
            {
                SetStatus("Source changed while transpilation was running; the generated preview was discarded.");
                return;
            }
            UpdateGeneratedC(result.CSource, result.CPath);
            PostToUi(SelectGeneratedCPage);
            SetStatus($"Transpilation succeeded; generated C saved to {result.CPath}. No native compilation was run.");
        }
        catch (OperationCanceledException) { SetStatus("Transpilation cancelled."); }
        catch (LanguageSyntaxException exception)
        {
            string message = $"KatjeCompiler translation error at line {exception.Diagnostic.Line}, column {exception.Diagnostic.Column}: {exception.Diagnostic.Message}";
            SetBuildOutput(message);
            AppendOutput(message + Environment.NewLine);
            ShowCompilerErrors("KatjeCompiler source errors", string.Empty, message,
                [new CompilerDiagnostic("Error", _sourcePath ?? string.Empty, exception.Diagnostic.Line, exception.Diagnostic.Column, exception.Diagnostic.Message)], generatedCode: false);
            SetStatus("Source translation reported an error.");
        }
        catch (Exception exception)
        {
            SetBuildOutput($"Transpilation failed: {exception.Message}");
            AppendOutput($"Transpilation failed: {exception.Message}");
            SetStatus("Transpilation failed.");
            _report(exception, "Transpile KatjeCompiler BASIC to C");
        }
    }

    public async Task CompileAsync()
    {
        string? sourcePath = _sourcePath;
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            SetStatus("Create or save a named project before compiling.");
            SetBuildOutput("Save the program into a named project before compiling.");
            AppendOutput("Save the program into a named project before compiling.");
            return;
        }
        if (!await SaveToPathAsync(sourcePath)) return;
        string source = ReadSource();
        sourcePath = _sourcePath;
        if (string.IsNullOrWhiteSpace(sourcePath)) return;
        try
        {
            SetBuildOutput($"Building BASIC project...{Environment.NewLine}");
            if (_workspaceTabs is not null)
                _workspaceTabs.SelectedTab = _workspaceTabs.TabPages.Cast<TabPage>().FirstOrDefault(page => page.Text == "Output") ?? _workspaceTabs.SelectedTab;
            SetStatus("Queued C generation and build...");
            BasicBuildArtifact artifact = await _tasks.Enqueue("Compile KatjeCompiler program", async context =>
            {
                context.AddMessage("System", "Loading compiler settings, parsing BASIC, and generating standalone C11.");
                BasicCompilerSettings settings = await _compilerSettings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string projectName = _workspace.GetProjectName(sourcePath);
                KatjeCompilerProjectConfiguration project = await _workspace.LoadConfigurationAsync(settings, projectName, context.CancellationToken).ConfigureAwait(false);
                bool useWsl = project.TargetPlatform == "Linux";
                if (useWsl && string.IsNullOrWhiteSpace(settings.WslDistribution))
                    throw new InvalidOperationException("This project targets Linux, but no WSL distribution is selected. Choose one in Compiler & Language Settings.");
                string cSource = ApplyBasicGraphicsResolution(CompilerCore.TranslateToC(".bas", source), project);
                RuntimeCoreBuildPlan runtimePlan = CompilerCore.CreateRuntimeBuildPlan(project, ".bas");
                cSource = CompilerCore.ComposeCSource(cSource, runtimePlan, project);
                cSource = CodeFormattingService.AddSourceFileComment(cSource, sourcePath);
                cSource = CodeFormattingService.Format(cSource, ".c");
                bool usesGraphics = cSource.Contains("#include <SDL2/SDL.h>", StringComparison.Ordinal);
                var compiler = new ClangCompilerDriver(useWsl ? settings.WslCompilerPath : settings.CompilerPath,
                    useWsl ? null : settings.TargetTriple, useWsl ? null : settings.Sysroot,
                    NativeLibraryDefaults.Sdl2PathForTarget(settings.Sdl2IncludeDirectory, useWsl),
                    NativeLibraryDefaults.Sdl2PathForTarget(settings.Sdl2LibraryDirectory, useWsl),
                    useWsl ? settings.WslDistribution : null);
                string projectDirectory = _workspace.GetProjectDirectory(settings, projectName);
                string sourceDirectory = Path.Combine(projectDirectory, "src");
                string objectDirectory = Path.Combine(projectDirectory, "obj");
                string binaryDirectory = Path.Combine(projectDirectory, "bin", project.TargetPlatform);
                Directory.CreateDirectory(sourceDirectory);
                Directory.CreateDirectory(objectDirectory);
                BasicProjectWorkspaceService.EnsurePlatformBinaryDirectories(projectDirectory);
                Directory.CreateDirectory(binaryDirectory);
                bool usesSqlite = cSource.Contains("#include \"sqlite3.h\"", StringComparison.Ordinal);
                if (usesSqlite)
                    await CompilerCore.PrepareRuntimeDependenciesAsync(project, sourceDirectory, context.CancellationToken).ConfigureAwait(false);
                string cPath = Path.Combine(sourceDirectory, projectName + ".c");
                string executablePath = Path.Combine(binaryDirectory, projectName + compiler.ExecutableExtension);
                string objectPath = Path.Combine(objectDirectory, projectName + (compiler.UsesWsl ? ".o" : ".obj"));
                if (File.Exists(sourcePath))
                {
                    string savedSource = await File.ReadAllTextAsync(sourcePath, context.CancellationToken).ConfigureAwait(false);
                    if (!string.Equals(savedSource, source, StringComparison.Ordinal))
                    {
                        string backupPath = await _workspace.CreateBackupAsync(sourcePath, savedSource, context.CancellationToken).ConfigureAwait(false);
                        context.AddMessage("System", $"Created pre-build source backup: {backupPath}");
                    }
                }
                await File.WriteAllTextAsync(sourcePath, source, context.CancellationToken).ConfigureAwait(false);
                await File.WriteAllTextAsync(cPath, cSource, context.CancellationToken).ConfigureAwait(false);
                context.AddMessage("System", $"Generated C source: {cPath}");
                UpdateGeneratedC(cSource, cPath);
                context.AddMessage("System", $"Compiler: {compiler.Executable}; target: {(compiler.UsesWsl ? $"WSL {settings.WslDistribution}" : string.IsNullOrWhiteSpace(settings.TargetTriple) ? "host default" : settings.TargetTriple)}");
                ClangCompilationResult compilation = await compiler.CompileAsync(cPath, executablePath, usesGraphics, context.CancellationToken, objectPath, usesSqlite,
                    outputReceived: StreamCompilerOutput).ConfigureAwait(false);
                ClangCompilationResult? assembly = null;
                if (compilation.Succeeded && !compiler.UsesMsvc)
                {
                    string assemblyPath = Path.ChangeExtension(cPath, ".s");
                    context.AddMessage("System", $"Generating Clang assembly output: {assemblyPath}");
                    assembly = await compiler.GenerateAssemblyAsync(cPath, assemblyPath, usesGraphics,
                        context.CancellationToken, usesSqlite, StreamCompilerOutput).ConfigureAwait(false);
                    context.AddMessage(assembly.Succeeded ? "System" : "Error", assembly.Succeeded
                        ? $"Assembly generated: {assemblyPath}{(usesSqlite ? $" and {Path.ChangeExtension(assemblyPath, ".sqlite.s")}" : string.Empty)}"
                        : $"Assembly generation failed with exit code {assembly.ExitCode}. {assembly.StandardError}");
                }
                context.AddMessage(compilation.Succeeded ? "System" : "Error", compilation.Succeeded
                    ? $"Compilation succeeded: {compilation.ExecutablePath}; object: {objectPath}"
                    : $"Compiler exited with code {compilation.ExitCode}. {compilation.StandardError}");
                return new BasicBuildArtifact(compilation, assembly, usesSqlite && assembly is { Succeeded: true }
                    ? Path.ChangeExtension(Path.ChangeExtension(cPath, ".s"), ".sqlite.s") : null, compiler.UsesMsvc);
            }, _documentLifetime?.Token ?? CancellationToken.None);
            ClangCompilationResult result = artifact.Compilation;
            string assemblyMessage = artifact.Assembly is { Succeeded: true } assembly
                ? $"Assembly output: {assembly.ExecutablePath}{(artifact.SqliteAssemblyPath is null ? string.Empty : $"; SQLite assembly: {artifact.SqliteAssemblyPath}")}{Environment.NewLine}{assembly.StandardOutput}{assembly.StandardError}"
                : artifact.Assembly is { } failedAssembly
                    ? $"Assembly generation failed (exit code {failedAssembly.ExitCode}).{Environment.NewLine}{failedAssembly.StandardOutput}{failedAssembly.StandardError}"
                    : artifact.AssemblyUnsupported ? "Assembly output unavailable: select Clang; cl.exe does not produce this assembly listing." + Environment.NewLine : string.Empty;
            string buildOutput = result.Succeeded
                ? $"Build succeeded: {result.ExecutablePath}{Environment.NewLine}{assemblyMessage}{result.StandardOutput}{result.StandardError}"
                : $"Build failed (exit code {result.ExitCode}).{Environment.NewLine}{assemblyMessage}{result.StandardOutput}{result.StandardError}";
            SetBuildOutput(buildOutput);
            AppendOutput(buildOutput);
            if (string.Equals(ReadSource(), source, StringComparison.Ordinal))
            {
                _dirty = false;
                UpdateTitle();
            }
            SetStatus(result.Succeeded
                ? artifact.Assembly is { Succeeded: false } ? "Build succeeded, but assembly generation failed; review Output."
                : artifact.AssemblyUnsupported ? "Build succeeded; select Clang to generate assembly output."
                : "Build succeeded; assembly output generated."
                : "The C compiler reported build errors.");
            if (!result.Succeeded || artifact.Assembly is { Succeeded: false })
                ShowCompilerErrors(result.Succeeded ? "KatjeCompiler assembly generation errors" : "KatjeCompiler compiler errors",
                    result.StandardOutput, result.StandardError + (artifact.Assembly is { Succeeded: false } assemblyFailure
                        ? Environment.NewLine + assemblyFailure.StandardError : string.Empty), generatedCode: true);
        }
        catch (OperationCanceledException) { SetStatus("Build cancelled."); }
        catch (LanguageSyntaxException exception)
        {
            string message = $"KatjeCompiler translation error at line {exception.Diagnostic.Line}, column {exception.Diagnostic.Column}: {exception.Diagnostic.Message}";
            SetBuildOutput(message);
            AppendOutput(message + Environment.NewLine);
            ShowCompilerErrors("KatjeCompiler source errors", string.Empty, message,
                [new CompilerDiagnostic("Error", _sourcePath ?? string.Empty, exception.Diagnostic.Line, exception.Diagnostic.Column, exception.Diagnostic.Message)], generatedCode: false);
            SetStatus("Source translation reported an error.");
        }
        catch (Exception exception)
        {
            SetBuildOutput($"Build failed: {exception.Message}");
            AppendOutput($"Build failed: {exception.Message}");
            SetStatus("Build failed.");
            _report(exception, "Compile BASIC program with configured C compiler");
        }
    }

    public void ShowGeneratedC()
    {
        if (_generated.TextLength == 0) { _ = GenerateCAsync(); return; }
        SelectGeneratedCPage();
    }

    public void SaveProgram() => SaveSource();
    public void SaveProgramAs() => OpenSavePicker();
    public void RunCompiledProgram() => RunCompiledProgramAsync();

    public void FormatSource() => _ = TransformSourceAsync("Format BASIC source", source => CodeFormattingService.Format(source, ".bas"), "BASIC source formatting applied.");

    public void RenumberLines() => _ = TransformSourceAsync("Renumber BASIC source", CodeFormattingService.RenumberBasic, "BASIC lines renumbered in multiples of 10.");

    private async Task TransformSourceAsync(string taskName, Func<string, string> transform, string successMessage)
    {
        string source = ReadSource();
        try
        {
            string transformed = await _tasks.Enqueue(taskName, context =>
            {
                context.AddMessage("System", taskName);
                return Task.FromResult(transform(source));
            }, _documentLifetime?.Token ?? CancellationToken.None);
            if (!string.Equals(ReadSource(), source, StringComparison.Ordinal))
            {
                SetStatus($"{taskName} discarded because the source changed while it was queued.");
                return;
            }
            _editor.Text = transformed;
            SetStatus(successMessage);
        }
        catch (OperationCanceledException) { SetStatus($"{taskName} cancelled."); }
        catch (Exception exception)
        {
            SetStatus($"{taskName} failed.");
            _report(exception, taskName);
        }
    }

    public void RunInterpreter() => _ = ExecuteInterpreterAsync(step: false);
    public void StepInterpreter() => _ = ExecuteInterpreterAsync(step: true);

    private async Task GenerateCAsync()
    {
        string source = ReadSource();
        KatjeCompilerProjectConfiguration configuration = _setupPage.CreateConfiguration(_projectTarget.SelectedItem as string ?? "Windows");
        try
        {
            SetStatus("Generating C11 source...");
            string cSource = await _tasks.Enqueue("Generate KatjeCompiler C source", context =>
            {
                context.AddMessage("System", "Parsing BASIC, resolving available runtime bindings, and emitting composed C11 source.");
                string generated = ApplyBasicGraphicsResolution(CompilerCore.TranslateToC(".bas", source), configuration);
                RuntimeCoreBuildPlan runtimePlan = CompilerCore.CreateRuntimeBuildPlan(configuration, ".bas");
                return Task.FromResult(CodeFormattingService.Format(
                    CompilerCore.ComposeCSource(generated, runtimePlan, configuration), ".c"));
            }, _documentLifetime?.Token ?? CancellationToken.None);
            UpdateGeneratedC(cSource, null);
            PostToUi(SelectGeneratedCPage);
            SetStatus("Generated C source is ready.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _report(exception, "Generate C source");
            SetStatus("C source generation failed.");
        }
    }

    private async Task ExecuteInterpreterAsync(bool step)
    {
        string source = ReadSource();
        try
        {
            SetStatus(step ? "Stepping interpreter..." : "Running interpreter...");
            await _tasks.Enqueue(step ? "Step KatjeCompiler interpreter" : "Run KatjeCompiler interpreter", async context =>
            {
                if (_interpreter is null || _interpreter.State is BasicExecutionState.Completed or BasicExecutionState.Stopped or BasicExecutionState.Faulted)
                {
                    BasicProgram program = new Parser().Parse(source);
                    _interpreter = new BasicInterpreter(program);
                    HookInterpreter(_interpreter);
                    context.AddMessage("System", "Interpreter initialized from the current editor source.");
                }
                context.AddMessage("System", step ? "Executing one BASIC statement." : "Interpreter run started.");
                if (step) await _interpreter.StepIntoAsync(context.CancellationToken).ConfigureAwait(false);
                else if (_interpreter.State == BasicExecutionState.Paused) await _interpreter.ContinueAsync(context.CancellationToken).ConfigureAwait(false);
                else await _interpreter.RunAsync(context.CancellationToken).ConfigureAwait(false);
                context.AddMessage("System", $"Interpreter state: {_interpreter.State}.");
                return _interpreter.State;
            }, _documentLifetime?.Token ?? CancellationToken.None);
            SetStatus($"Interpreter {_interpreter?.State.ToString().ToLowerInvariant()}.");
            RefreshVariables();
        }
        catch (OperationCanceledException) { SetStatus("Interpreter stopped."); }
        catch (Exception exception)
        {
            AppendOutput($"Interpreter error: {exception.Message}");
            SetStatus("Interpreter failed.");
            _report(exception, step ? "Step BASIC interpreter" : "Run BASIC interpreter");
        }
    }

    private void HookInterpreter(BasicInterpreter interpreter)
    {
        interpreter.OnLineExecuting += line => PostToUi(() =>
        {
            _documentStatus.Text = $"Executing BASIC line {line}";
            RefreshVariables();
        });
        interpreter.OnConsoleOutput += AppendOutput;
        interpreter.OnConsoleInputRequested += RequestConsoleInputAsync;
        interpreter.OnScreenUpdated += pixels => PostToUi(() => UpdateGraphics(interpreter.Screen, pixels));
        interpreter.OnStateChanged += state => PostToUi(() =>
        {
            _documentStatus.Text = $"Interpreter {state.ToString().ToLowerInvariant()}";
            RefreshVariables();
        });
    }

    private Task<string> RequestConsoleInputAsync(string prompt, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        PostToUi(() =>
        {
            _pendingInput?.TrySetException(new InvalidOperationException("A second input request replaced an unanswered request."));
            _pendingInput = completion;
            _documentStatus.Text = $"Input required: {prompt}";
            if (Controls.Find("ConsoleInput", true).FirstOrDefault() is TextBox inputBox)
            {
                inputBox.Enabled = true;
                inputBox.Focus();
            }
        });
        cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        return completion.Task;
    }

    private Control BuildDocumentLayout()
    {
        var pageTabs = new TabControl { Name = "WorkspaceTabs", Dock = DockStyle.Fill };
        _workspaceTabs = pageTabs;
        var sourcePage = new TabPage("Source & Debug");
        var outputPage = new TabPage("Output");
        var generatedPage = new TabPage("Generated C");
        var graphicsPage = new TabPage("Graphics Preview");
        var projectFilesPage = new TabPage("Project Files");
        var aboutPage = new TabPage("About");

        var sourceLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        sourceLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 72));
        sourceLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 28));
        var horizontal = new SplitContainer { Name = "VariableWatchSplit", Dock = DockStyle.Fill, Orientation = Orientation.Vertical, FixedPanel = FixedPanel.Panel2 };
        horizontal.SizeChanged += (_, _) => ClampSplitterDistance(horizontal, 0.68);
        horizontal.Panel1.Controls.Add(_editor);
        horizontal.Panel2.Controls.Add(_variables);
        horizontal.Panel2.Padding = new Padding(6);
        horizontal.Panel2.Controls.Add(new Label { Text = "Variable Watch", Dock = DockStyle.Top, Height = 24, Font = new Font("Segoe UI", 9F, FontStyle.Bold) });
        sourceLayout.Controls.Add(horizontal, 0, 0);
        var outputPanel = new Panel { Dock = DockStyle.Fill };
        outputPanel.Controls.Add(_output);
        var inputStrip = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 30, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        inputStrip.Controls.Add(new Label { Text = "Input:", AutoSize = true, Padding = new Padding(0, 5, 0, 0) });
        var consoleInput = new TextBox { Name = "ConsoleInput", Width = 450, Enabled = false };
        var sendInput = new Button { Text = "Send", AutoSize = true, Enabled = false };
        sendInput.Click += (_, _) =>
        {
            if (_pendingInput is null) return;
            _pendingInput.TrySetResult(consoleInput.Text);
            _pendingInput = null;
            consoleInput.Clear();
            consoleInput.Enabled = false;
            sendInput.Enabled = false;
        };
        consoleInput.TextChanged += (_, _) => sendInput.Enabled = _pendingInput is not null;
        consoleInput.KeyDown += (_, args) => { if (args.KeyCode == Keys.Enter && sendInput.Enabled) { args.Handled = true; sendInput.PerformClick(); } };
        inputStrip.Controls.Add(consoleInput);
        inputStrip.Controls.Add(sendInput);
        outputPanel.Controls.Add(inputStrip);
        sourceLayout.Controls.Add(outputPanel, 0, 1);
        sourcePage.Controls.Add(sourceLayout);
        var buildOutputPanel = new Panel { Dock = DockStyle.Fill };
        buildOutputPanel.Controls.Add(_buildOutput);
        var buildOutputCommands = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(4) };
        var copyBuildOutput = new Button { Text = "Copy", AutoSize = true };
        copyBuildOutput.Click += (_, _) => CopyBuildOutput();
        buildOutputCommands.Controls.Add(copyBuildOutput);
        buildOutputPanel.Controls.Add(buildOutputCommands);
        outputPage.Controls.Add(buildOutputPanel);
        generatedPage.Controls.Add(_generated);
        graphicsPage.Controls.Add(_graphics);
        projectFilesPage.Controls.Add(_projectFiles);
        aboutPage.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(24),
            TextAlign = ContentAlignment.TopLeft,
            Text = "KatjeCompiler Studio edits numbered and unnumbered BASIC programs, runs them in a cancellable step interpreter, and uses the BASIC language core to emit portable C11 before compiling with Clang.\r\n\r\nF5 runs or continues from the source page and refreshes the project file index on the Project Files page; F10 steps, and F7 generates and compiles. Choose a Windows or Linux target for each project. Configure LLVM Clang, workspace, and WSL settings from Tools > Compiler & Language Settings. C and classic Pascal source also use their language cores and build through generated C. Native graphics programs require SDL2 development files."
        });
        pageTabs.TabPages.AddRange([sourcePage, outputPage, generatedPage, graphicsPage, _setupPage, _helpPage, projectFilesPage, aboutPage]);

        var commands = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top };
        commands.Items.Add(new ToolStripButton("New", null, (_, _) => NewSource()) { ToolTipText = "Clear the current editor" });
        commands.Items.Add(new ToolStripButton("Open", null, (_, _) => OpenSourcePicker()) { ToolTipText = "Open a .bas source file" });
        commands.Items.Add(new ToolStripButton("Save", null, (_, _) => SaveSource()) { ToolTipText = "Save the current BASIC source" });
        commands.Items.Add(new ToolStripLabel("Target:"));
        commands.Items.Add(_projectTarget);
        commands.Items.Add(new ToolStripButton("AI Help", null, (_, _) => OpenLanguageAssistant()) { ToolTipText = "Ask AI for help using supported BASIC syntax" });
        commands.Items.Add(new ToolStripButton("AutoFix", null, async (_, _) => await AutoFixAsync()) { ToolTipText = "Ask AI to repair BASIC-to-C translation errors; review before applying" });
        commands.Items.Add(new ToolStripButton("Format", null, (_, _) => FormatSource()) { ToolTipText = "Trim trailing whitespace from BASIC source" });
        commands.Items.Add(new ToolStripButton("Renumber", null, (_, _) => RenumberLines()) { ToolTipText = "Renumber non-empty BASIC lines 10, 20, 30, ..." });
        commands.Items.Add(new ToolStripSeparator());
        commands.Items.Add(new ToolStripButton("Generated C", null, (_, _) => ShowGeneratedC()) { ToolTipText = "View generated single-file C11" });
        commands.Items.Add(new ToolStripButton("Run (F5)", null, (_, _) => RunInterpreter()) { ToolTipText = "Run or continue in the interpreter" });
        commands.Items.Add(new ToolStripButton("Step (F10)", null, (_, _) => StepInterpreter()) { ToolTipText = "Execute one BASIC statement" });
        commands.Items.Add(new ToolStripButton("Stop", null, (_, _) => _interpreter?.Stop()) { ToolTipText = "Stop interpreter execution" });
        commands.Items.Add(new ToolStripButton("Transpile", null, async (_, _) => await TranspileAsync()) { ToolTipText = "Translate BASIC to generated C without compiling it" });
        commands.Items.Add(new ToolStripButton("Compile (F7)", null, (_, _) => _ = CompileAsync()) { ToolTipText = "Translate BASIC to C and compile the generated C" });
        commands.Items.Add(new ToolStripButton("Run compiled", null, (_, _) => RunCompiledProgram()) { ToolTipText = "Run the last compiled executable natively or in the selected WSL distribution" });
        commands.Items.Add(new ToolStripSeparator());
        commands.Items.Add(new ToolStripButton("All Tasks", null, (_, _) => OpenTasksDocument()) { ToolTipText = "View queued, active, and completed work" });

        var status = new StatusStrip();
        status.Items.AddRange([_documentStatus, _cursorStatus, _sourceStatus]);
        var layout = new Panel { Dock = DockStyle.Fill };
        layout.Controls.Add(pageTabs);
        layout.Controls.Add(status);
        layout.Controls.Add(commands);
        return layout;
    }

    private static void ClampSplitterDistance(SplitContainer container, double preferredRatio)
    {
        if (!container.IsHandleCreated || container.IsDisposed) return;
        int available = (container.Orientation == Orientation.Vertical ? container.ClientSize.Width : container.ClientSize.Height) - container.SplitterWidth;
        if (available <= 0) return;
        int minimum = Math.Min(50, available / 10);
        int maximum = Math.Max(minimum, available - minimum);
        int preferred = available < 200 ? available / 10 : (int)(available * preferredRatio);
        container.Panel1MinSize = minimum;
        container.Panel2MinSize = minimum;
        container.SplitterDistance = Math.Clamp(preferred, minimum, maximum);
    }

    private void ConfigureEditor(FastColoredTextBox editor, bool readOnly)
    {
        editor.ReadOnly = readOnly;
        editor.Language = Language.Custom;
        editor.Font = new Font("Consolas", 11F);
        editor.BackColor = Color.FromArgb(30, 30, 30);
        editor.ForeColor = Color.Gainsboro;
        editor.LineNumberColor = Color.Gray;
        editor.IndentBackColor = Color.FromArgb(40, 40, 40);
        editor.SelectionColor = Color.FromArgb(70, 90, 130);
        editor.WordWrap = false;
        editor.ShowLineNumbers = true;
    }

    private void NewSource()
    {
        _editor.Text = string.Empty;
        _sourcePath = null;
        _dirty = false;
        _sourceStatus.Text = "Untitled.bas";
        _interpreter?.Stop();
        _interpreter = null;
        UpdateTitle();
    }

    private void OpenSourcePicker()
    {
        var picker = new BasicSourcePickerDocument(path => _ = LoadSourceAsync(path, _documentLifetime?.Token ?? CancellationToken.None), saveMode: false)
        { MdiParent = MdiParent };
        picker.Show();
        picker.Activate();
    }

    private void SaveSource()
    {
        if (!string.IsNullOrWhiteSpace(_sourcePath)) { _ = SaveToPathAsync(_sourcePath); return; }
        OpenSavePicker();
    }

    private void OpenSavePicker()
    {
        var picker = new BasicSourcePickerDocument(path => _ = SaveToPathAsync(path), saveMode: true) { MdiParent = MdiParent };
        picker.Show();
        picker.Activate();
    }

    private void SelectGeneratedCPage()
    {
        if (Controls.Find("WorkspaceTabs", true).FirstOrDefault() is TabControl tabs) tabs.SelectedIndex = 1;
    }

    private async Task<string> ResolveProjectDirectoryAsync(CancellationToken cancellationToken)
    {
        string sourcePath = _sourcePath ?? throw new InvalidOperationException("Save this source into a project before browsing its files.");
        BasicCompilerSettings settings = await _compilerSettings.LoadAsync(cancellationToken).ConfigureAwait(false);
        return _workspace.GetProjectDirectory(settings, Path.GetFileNameWithoutExtension(sourcePath));
    }

    private void OpenProjectFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        string fullPath = Path.GetFullPath(path);
        if (string.Equals(fullPath, _sourcePath, StringComparison.OrdinalIgnoreCase))
        {
            if (Controls.Find("WorkspaceTabs", true).FirstOrDefault() is TabControl tabs) tabs.SelectedIndex = 0;
            _editor.Focus();
            return;
        }
        if (MdiParent is MdiMainForm main) main.OpenProjectFile(fullPath);
    }

    private async Task LoadSourceAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            string fullPath = Path.GetFullPath(path);
            (string ManagedPath, string Source, KatjeCompilerProjectConfiguration Configuration) loaded = await _tasks.Enqueue("Open KatjeCompiler source", async context =>
            {
                context.AddMessage("System", $"Opening BASIC source file: {Path.GetFileName(fullPath)}");
                BasicCompilerSettings settings = await _compilerSettings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string projectName = Path.GetFileNameWithoutExtension(fullPath);
                string projectSource = _workspace.GetSourcePath(settings, projectName);
                string managedPath = string.Equals(fullPath, projectSource, StringComparison.OrdinalIgnoreCase)
                    ? projectSource
                    : await _workspace.ImportSourceAsync(settings, fullPath, context.CancellationToken).ConfigureAwait(false);
                string sourceText = await File.ReadAllTextAsync(managedPath, context.CancellationToken).ConfigureAwait(false);
                KatjeCompilerProjectConfiguration configuration = await _workspace.LoadConfigurationAsync(settings, projectName, context.CancellationToken).ConfigureAwait(false);
                return (managedPath, sourceText, configuration);
            }, cancellationToken);
            _editor.Text = loaded.Source;
            _sourcePath = loaded.ManagedPath;
            SourcePathChanged?.Invoke(_sourcePath);
            _loadingTarget = true;
            _projectTarget.SelectedItem = loaded.Configuration.TargetPlatform;
            _setupPage.Apply(loaded.Configuration);
            _loadingTarget = false;
            _sourceStatus.Text = loaded.ManagedPath;
            _dirty = false;
            _interpreter?.Stop();
            _interpreter = null;
            UpdateTitle();
            SetStatus("Source loaded.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _report(exception, $"Open BASIC source: {path}");
        }
    }

    private async Task<bool> SaveToPathAsync(string path)
    {
        string source = ReadSource();
        string targetPlatform = _projectTarget.SelectedItem as string ?? "Windows";
        try
        {
            string fullPath = Path.GetFullPath(path);
            if (!Path.HasExtension(fullPath)) fullPath += ".bas";
            if (!Path.GetExtension(fullPath).Equals(".bas", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("BASIC source must use the .bas extension.", nameof(path));
            string requestedName = BasicProjectWorkspaceService.ValidateProjectName(Path.GetFileNameWithoutExtension(fullPath));
            string managedPath = await _tasks.Enqueue("Save KatjeCompiler source", async context =>
            {
                BasicCompilerSettings settings = await _compilerSettings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                string targetPath = _workspace.GetSourcePath(settings, requestedName);
                string projectDirectory = _workspace.GetProjectDirectory(settings, requestedName);
                Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
                Directory.CreateDirectory(Path.Combine(projectDirectory, "obj"));
                BasicProjectWorkspaceService.EnsurePlatformBinaryDirectories(projectDirectory);
                Directory.CreateDirectory(Path.Combine(projectDirectory, "backups"));
                await _workspace.SaveConfigurationAsync(settings, requestedName, targetPlatform, context.CancellationToken).ConfigureAwait(false);
                if (File.Exists(targetPath))
                {
                    string oldSource = await File.ReadAllTextAsync(targetPath, context.CancellationToken).ConfigureAwait(false);
                    if (!string.Equals(oldSource, source, StringComparison.Ordinal))
                    {
                        string backupPath = await _workspace.CreateBackupAsync(targetPath, oldSource, context.CancellationToken).ConfigureAwait(false);
                        context.AddMessage("System", $"Created pre-overwrite backup: {backupPath}");
                    }
                }
                context.AddMessage("System", $"Writing project source: {targetPath}");
                await File.WriteAllTextAsync(targetPath, source, context.CancellationToken).ConfigureAwait(false);
                return targetPath;
            }, _documentLifetime?.Token ?? CancellationToken.None);
            _sourcePath = managedPath;
            SourcePathChanged?.Invoke(_sourcePath);
            _sourceStatus.Text = managedPath;
            _dirty = !string.Equals(ReadSource(), source, StringComparison.Ordinal);
            UpdateTitle();
            SetStatus(_dirty ? "Saved the previous revision; newer edits remain unsaved." : "Source saved.");
            return !_dirty;
        }
        catch (OperationCanceledException) { SetStatus("Source save cancelled."); return false; }
        catch (Exception exception)
        {
            SetStatus("Could not save source.");
            _report(exception, $"Save BASIC source: {path}");
            return false;
        }
    }

    private async Task CreatePeriodicBackupAsync()
    {
        if (!_dirty || _backupInProgress || string.IsNullOrWhiteSpace(_sourcePath) || IsDisposed || Disposing) return;
        _backupInProgress = true;
        string source = ReadSource();
        string sourcePath = _sourcePath;
        try
        {
            string backupPath = await _tasks.Enqueue("Back up unsaved KatjeCompiler source", async context =>
            {
                string path = await _workspace.CreateBackupAsync(sourcePath, source, context.CancellationToken).ConfigureAwait(false);
                context.AddMessage("System", $"Backed up unsaved project source: {path}");
                return path;
            }, _documentLifetime?.Token ?? CancellationToken.None);
            SetStatus($"Automatic source backup created: {Path.GetFileName(backupPath)}");
        }
        catch (OperationCanceledException) { }
        catch (Exception exception) { _report(exception, "Create automatic BASIC source backup"); }
        finally { _backupInProgress = false; }
    }

    private void RunCompiledProgramAsync()
    {
        if (string.IsNullOrWhiteSpace(_sourcePath)) { SetStatus("Save a named project and compile it before running."); return; }
        if (MdiParent is not MdiMainForm main) { SetStatus("The interactive terminal requires the main workspace."); return; }
        string sourcePath = _sourcePath;
        string projectName = _workspace.GetProjectName(sourcePath);
        IDisposable? runReservation = main.TryReserveProjectRun(sourcePath, running => SetStatus(running ? "Running" : "Program finished."));
        if (runReservation is null) return;
        try
        {
            main.OpenCompiledProgramTerminal($"BASIC: {projectName}", "Run compiled KatjeCompiler program", async cancellationToken =>
            {
                BasicCompilerSettings settings = await _compilerSettings.LoadAsync(cancellationToken).ConfigureAwait(false);
                KatjeCompilerProjectConfiguration project = await _workspace.LoadConfigurationAsync(settings, projectName, cancellationToken).ConfigureAwait(false);
                bool useWsl = project.TargetPlatform == "Linux";
                if (useWsl && string.IsNullOrWhiteSpace(settings.WslDistribution))
                    throw new InvalidOperationException("This project targets Linux, but no WSL distribution is selected. Choose one in Compiler & Language Settings.");
                string projectDirectory = _workspace.GetProjectDirectory(settings, projectName);
                string executablePath = Path.Combine(projectDirectory, "bin", project.TargetPlatform, projectName + (useWsl ? string.Empty : ".exe"));
                if (!File.Exists(executablePath))
                {
                    string legacyPath = Path.Combine(projectDirectory, "bin", projectName + (useWsl ? string.Empty : ".exe"));
                    if (!File.Exists(legacyPath)) throw new FileNotFoundException("Compile the project first; its executable was not found.", executablePath);
                    executablePath = legacyPath;
                }
                return useWsl
                    ? WslDistributionService.CreateStartInfo(settings.WslDistribution, executablePath, [], Path.GetDirectoryName(executablePath))
                    : new ProcessStartInfo(executablePath) { WorkingDirectory = Path.GetDirectoryName(executablePath)! };
            }, _report, runReservation);
            runReservation = null;
            }
            finally
            {
                runReservation?.Dispose();
            }
    }

    private void OpenTasksDocument()
    {
        if (MdiParent is not Form parent) return;
        TaskManagerDocumentForm? existing = parent.MdiChildren.OfType<TaskManagerDocumentForm>().FirstOrDefault();
        if (existing is not null) { existing.Activate(); return; }
        var document = new TaskManagerDocumentForm([(IBackgroundTaskSource)_tasks]) { MdiParent = parent };
        document.Show();
    }

    private static string ApplyBasicGraphicsResolution(string source, KatjeCompilerProjectConfiguration configuration) =>
        source.Replace("#define BASIC_WIDTH 640", $"#define BASIC_WIDTH {configuration.ScreenWidth}", StringComparison.Ordinal)
            .Replace("#define BASIC_HEIGHT 480", $"#define BASIC_HEIGHT {configuration.ScreenHeight}", StringComparison.Ordinal);

    private void UpdateGeneratedC(string source, string? path)
    {
        PostToUi(() =>
        {
            _generated.Text = source;
            LanguageEditorStyling.Apply(_generated, CompilerCore.GetLanguage(".c"), ignoreCase: false);
            if (path is not null) _sourceStatus.Text = $"Generated: {path}";
        });
    }

    private void UpdateGraphics(VirtualScreen8Bit screen, ReadOnlyMemory<byte> pixels)
    {
        var bitmap = new Bitmap(VirtualScreen8Bit.Width, VirtualScreen8Bit.Height, PixelFormat.Format32bppArgb);
        BitmapData data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            byte[] indices = pixels.ToArray();
            uint[] palette = screen.Palette.ToArray();
            uint[] colors = new uint[indices.Length];
            for (int i = 0; i < indices.Length; i++) colors[i] = palette[indices[i]];
            Marshal.Copy(MemoryMarshal.AsBytes(colors.AsSpan()).ToArray(), 0, data.Scan0, colors.Length * sizeof(uint));
        }
        finally { bitmap.UnlockBits(data); }
        Image? old = _graphics.Image;
        _graphics.Image = bitmap;
        old?.Dispose();
    }

    private void RefreshVariables()
    {
        if (IsDisposed || Disposing) return;
        if (InvokeRequired) { try { BeginInvoke(RefreshVariables); } catch (InvalidOperationException) { } return; }
        _variables.Rows.Clear();
        if (_interpreter is null) return;
        foreach ((string name, BasicValue value) in _interpreter.Variables.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
            _variables.Rows.Add(name, value.AsString());
    }

    private void SetBuildOutput(string text)
    {
        _buildOutput.Text = text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Replace("\n", Environment.NewLine, StringComparison.Ordinal);
        _buildOutput.SelectAll();
        _buildOutput.SelectionColor = _buildOutput.ForeColor;
        _buildOutput.SelectionBackColor = _buildOutput.BackColor;
        MatchCollection diagnostics = Regex.Matches(_buildOutput.Text,
            @"(?im)^.*\b(?<severity>fatal\s+error|error|warning|failed|failure)\b.*$", RegexOptions.CultureInvariant);
        foreach (Match match in diagnostics)
        {
            _buildOutput.Select(match.Index, match.Length);
            bool isWarning = match.Groups["severity"].Value.Equals("warning", StringComparison.OrdinalIgnoreCase);
            _buildOutput.SelectionColor = isWarning ? Color.DarkGoldenrod : Color.DarkRed;
            _buildOutput.SelectionBackColor = isWarning ? Color.LemonChiffon : Color.MistyRose;
        }
        _buildOutput.Select(0, 0);
        if (diagnostics.Count > 0 && _workspaceTabs is not null)
            _workspaceTabs.SelectedTab = _workspaceTabs.TabPages.Cast<TabPage>().FirstOrDefault(page => page.Text == "Output") ?? _workspaceTabs.SelectedTab;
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
        _buildOutput.AppendText(text);
        _buildOutput.SelectionStart = _buildOutput.TextLength;
        _buildOutput.ScrollToCaret();
    }

    private void CopyBuildOutput()
    {
        if (_buildOutput.TextLength == 0) return;
        try { Clipboard.SetText(_buildOutput.Text); }
        catch (Exception exception) when (exception is ExternalException or ThreadStateException)
        {
            _report(exception, "Copy compiler output to clipboard");
        }
    }

    private void AppendOutput(string text)
    {
        if (IsDisposed || Disposing) return;
        if (InvokeRequired) { try { BeginInvoke(() => AppendOutput(text)); } catch (InvalidOperationException) { } return; }
        _output.AppendText(text);
        _output.SelectionStart = _output.TextLength;
        _output.ScrollToCaret();
    }

    private void SetStatus(string text)
    {
        if (IsDisposed || Disposing) return;
        if (InvokeRequired) { try { BeginInvoke(() => SetStatus(text)); } catch (InvalidOperationException) { } return; }
        _documentStatus.Text = text;
        _setMainStatus(text);
    }

    private string ReadSource() => InvokeRequired ? (string)Invoke(() => _editor.Text)! : _editor.Text;

    private void ApplySyntaxHighlighting() => LanguageEditorStyling.Apply(_editor, _languageCore, ignoreCase: true);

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
        FastColoredTextBox editor = generatedCode ? _generated : _editor;
        if (generatedCode && Controls.Find("WorkspaceTabs", true).FirstOrDefault() is TabControl tabs)
            tabs.SelectedIndex = 1;
        if (diagnostic.Line < 1 || diagnostic.Line > editor.LinesCount) return;
        editor.SetSelectedLine(diagnostic.Line - 1);
        editor.DoRangeVisible(editor.Selection);
        editor.Focus();
    }

    private async Task SaveProjectTargetAsync()
    {
        if (_loadingTarget || string.IsNullOrWhiteSpace(_sourcePath) || _projectTarget.SelectedItem is not string target) return;
        string projectName = Path.GetFileNameWithoutExtension(_sourcePath);
        KatjeCompilerProjectConfiguration configuration = _setupPage.CreateConfiguration(target);
        try
        {
            await _tasks.Enqueue("Save project setup", async context =>
            {
                BasicCompilerSettings settings = await _compilerSettings.LoadAsync(context.CancellationToken).ConfigureAwait(false);
                await _workspace.SaveConfigurationAsync(settings, projectName, configuration, context.CancellationToken).ConfigureAwait(false);
                return true;
            }, _documentLifetime?.Token ?? CancellationToken.None);
            SetStatus("Project setup saved.");
        }
        catch (OperationCanceledException) { }
        catch (Exception exception) { _report(exception, "Save project build target"); }
    }

    private void OpenLanguageAssistant()
    {
        string source = ReadSource();
        if (MdiParent is MdiMainForm main) main.OpenLanguageAssistant(_languageCore, source, _sourcePath, code => ApplyAiCode(code, source));
    }

    private async Task AutoFixAsync()
    {
        string source = ReadSource();
        if (string.IsNullOrWhiteSpace(_sourcePath)) { SetStatus("Save this project before using AutoFix."); return; }
        try
        {
            string? conversionError = await _tasks.Enqueue("Check BASIC source conversion for AutoFix", context =>
            {
                context.AddMessage("System", "Checking BASIC-to-C translation before requesting a repair.");
                try
                {
                    _ = CompilerCore.TranslateToC(".bas", source);
                    return Task.FromResult<string?>(null);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    context.AddMessage("Error", exception.Message);
                    return Task.FromResult<string?>(exception.Message);
                }
            }, _documentLifetime?.Token ?? CancellationToken.None);
            if (!string.Equals(ReadSource(), source, StringComparison.Ordinal))
            {
                SetStatus("Source changed while conversion was checked; AutoFix was cancelled.");
                return;
            }
            if (conversionError is null)
            {
                SetStatus("BASIC-to-C conversion succeeded; AutoFix only addresses translation errors.");
                return;
            }
            string prompt = $"AutoFix request: Repair only the source-to-C conversion error shown below. Return a complete corrected BASIC source file, preserve intended behavior, and use only syntax supported by the BASIC manual. Do not repair native C compilation or linker errors.\r\n\r\nSOURCE-TO-C CONVERSION ERROR:\r\n{conversionError}";
            if (MdiParent is MdiMainForm main)
                main.OpenLanguageAssistant(_languageCore, source, _sourcePath, code => ApplyAiCode(code, source), prompt,
                    submitInitialPrompt: true, validateSourceTranslation: true);
        }
        catch (OperationCanceledException) { SetStatus("AutoFix cancelled."); }
        catch (Exception exception)
        {
            SetStatus("AutoFix could not inspect the source conversion.");
            _report(exception, "Check BASIC source conversion for AutoFix");
        }
    }

    public bool ApplyAiCode(string code, string sourceAtRequest)
    {
        if (IsDisposed || Disposing) return false;
        if (!string.Equals(ReadSource(), sourceAtRequest, StringComparison.Ordinal))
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

    private void UpdateTitle() => Text = $"{(_sourcePath is null ? "Untitled BASIC Program" : Path.GetFileName(_sourcePath))}{(_dirty ? " *" : string.Empty)}";

    private void PostToUi(Action action)
    {
        if (IsDisposed || Disposing) return;
        if (InvokeRequired) { try { BeginInvoke(action); } catch (InvalidOperationException) { } }
        else action();
    }
}
