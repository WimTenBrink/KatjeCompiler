namespace Browser;

public sealed class BrowserChatDocument : Form
{
    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".txt", ".md", ".markdown", ".csv", ".tsv", ".json", ".xml", ".html", ".htm", ".css", ".js", ".ts", ".cs", ".sql", ".log", ".ini", ".yaml", ".yml", ".toml", ".ps1", ".py", ".java", ".go", ".rs", ".cpp", ".h" };
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff" };
    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".wav", ".mp3", ".m4a", ".ogg", ".flac", ".aac" };
    private const int MaximumAttachmentBytes = 10 * 1024 * 1024;
    private const int MaximumTextCharacters = 500_000;

    private readonly AiProviderVaultService _vault;
    private readonly AiModelCatalogService _catalog;
    private readonly AiTaskQueueService _tasks;
    private readonly WindowLayoutService _layout;
    private readonly ISharedDocumentService _documents;
    private readonly Action<string> _openFile;
    private readonly Action<string> _openFolder;
    private readonly Action<Exception, string> _report;
    private readonly Func<string?> _getLastFolder;
    private readonly Action<string> _saveLastFolder;
    private readonly string _settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Katje", "KatjeCompiler", "chat-settings.json");
    private readonly ComboBox _provider = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
    private readonly ComboBox _model = new() { DropDownStyle = ComboBoxStyle.DropDown, Width = 280 };
    private readonly ComboBox _key = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private readonly ListBox _attachments = new() { Dock = DockStyle.Fill, AllowDrop = true, SelectionMode = SelectionMode.MultiExtended };
    private readonly RichTextBox _conversation = new() { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = true, DetectUrls = true, BackColor = Color.White };
    private readonly TextBox _prompt = new() { Dock = DockStyle.Fill, Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, PlaceholderText = "Ask the selected AI provider. Drop files here to attach them." };
    private readonly Button _send = new() { Text = "Send", AutoSize = true };
    private readonly ToolStripStatusLabel _status = new("Ready") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly CancellationTokenSource _lifetime = new();
    private readonly List<string> _attachedPaths = [];
    private string? _latestResponse;
    private ChatPreferences _preferences = new(null, null, null);
    private bool _loadingSelections = true;
    private Point _attachmentDragOrigin;
    private bool _attachmentDragStarted;

    public BrowserChatDocument(AiProviderVaultService vault, AiModelCatalogService catalog, AiTaskQueueService tasks,
        WindowLayoutService layout, ISharedDocumentService documents, Action<string> openFile, Action<string> openFolder,
        Action<Exception, string> exceptionReporter, Func<string?> getLastFolder, Action<string> saveLastFolder)
    {
        _vault = vault;
        _catalog = catalog;
        _tasks = tasks;
        _layout = layout;
        _documents = documents;
        _openFile = openFile;
        _openFolder = openFolder;
        _report = exceptionReporter;
        _getLastFolder = getLastFolder;
        _saveLastFolder = saveLastFolder;
        _preferences = LoadChatPreferences();
        Text = "AI Chat";
        Size = new Size(1100, 760);
        MinimumSize = new Size(760, 520);
        _provider.DisplayMember = nameof(ProviderOption.Name);
        foreach (IAiProviderDefinition definition in AiProviderRegistry.All.OrderBy(item => item.Key.ToString(), StringComparer.OrdinalIgnoreCase))
            _provider.Items.Add(new ProviderOption(definition.Key, definition.Key.ToString(), definition.CredentialProviderName));
        _provider.SelectedIndexChanged += (_, _) => HandleProviderSelectionChanged();
        _model.Validated += (_, _) => SaveChatPreferences();
        _key.SelectedIndexChanged += (_, _) => { if (!_loadingSelections) SaveChatPreferences(); };
        _provider.SelectedIndex = SelectDefaultProvider();
        _loadingSelections = false;
        _attachments.MouseDown += (_, e) => { _attachmentDragOrigin = e.Location; _attachmentDragStarted = false; };
        _attachments.MouseMove += OnAttachmentMouseMove;
        _attachments.MouseUp += (_, _) => _attachmentDragStarted = false;
        _attachments.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        _attachments.DragDrop += (_, e) => AddDroppedFiles(e);
        FileTransferNotifications.Completed += OnFileTransferCompleted;
        _prompt.AllowDrop = true;
        _prompt.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        _prompt.DragDrop += (_, e) => AddDroppedFiles(e);
        _send.Click += async (_, _) => await SendAsync();

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(6) };
        toolbar.Controls.AddRange([new Label { Text = "Provider:", AutoSize = true, Margin = new Padding(2, 6, 2, 0) }, _provider,
            new Label { Text = "Model:", AutoSize = true, Margin = new Padding(8, 6, 2, 0) }, _model,
            new Label { Text = "Key:", AutoSize = true, Margin = new Padding(8, 6, 2, 0) }, _key,
            CreateButton("Refresh models", async (_, _) => await RefreshModelsAsync()),
            CreateButton("Browse attachments", (_, _) => OpenAttachmentBrowser()),
            CreateButton("Remove selected", (_, _) => RemoveSelectedAttachment()),
            CreateButton("Save Markdown report", (_, _) => SaveReport()), _send]);
        var right = new SplitContainer { Size = new Size(1000, 600), Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, Panel1MinSize = 120, Panel2MinSize = 90, SplitterDistance = 400 };
        right.Panel1.Controls.Add(_conversation);
        right.Panel2.Controls.Add(_prompt);
        var workspace = new SplitContainer { Size = new Size(1000, 600), Dock = DockStyle.Fill, Orientation = Orientation.Vertical, Panel1MinSize = 160, Panel2MinSize = 400, SplitterDistance = 230 };
        workspace.Panel1.Controls.Add(_attachments);
        workspace.Panel2.Controls.Add(right);
        var status = new StatusStrip();
        status.Items.Add(_status);
        var chatPage = new TabPage("Chat");
        chatPage.Controls.Add(workspace);
        chatPage.Controls.Add(toolbar);
        chatPage.Controls.Add(status);
        var about = new TabPage("About");
        about.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(18),
            Text = "Chat uses the selected provider, model, and named key from the shared protected AI provider vault. The chat remembers those selections in Browser settings; only the key name is saved there, never the secret value. Requests run through the cancellable shared AI task queue. Drop files from either browser document onto Chat to attach them, or drag an attachment back to a browser to copy or move it. Dropped text files are read as prompt context; one image or audio file may be sent when the provider supports it. Attach only files you intend to send. This chat does not execute external actions or modify source files. A generated response can be saved as a Markdown report."
        });
        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.AddRange([chatPage, about]);
        Controls.Add(tabs);
        Shown += (_, _) => { SetSplitters(workspace, right); };
        workspace.SizeChanged += (_, _) => SetSplitters(workspace, right);
        right.SizeChanged += (_, _) => SetSplitters(workspace, right);
        _layout.TrackSplitterDistance(this, workspace, nameof(BrowserChatDocument) + ".Attachments", 230);
        _layout.TrackSplitterDistance(this, right, nameof(BrowserChatDocument) + ".Conversation", 400);
        FormClosed += (_, _) =>
        {
            FileTransferNotifications.Completed -= OnFileTransferCompleted;
            _lifetime.Cancel();
            _lifetime.Dispose();
        };
    }

    private sealed record ProviderOption(AiProviderKey Key, string Name, string CredentialProviderName);
    private sealed record ChatPreferences(string? ProviderId, string? ModelId, string? KeyName);

    public void SetPrompt(string prompt)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        _prompt.Text = prompt;
        _prompt.SelectionStart = 0;
        _prompt.SelectionLength = 0;
    }

    private ChatPreferences LoadChatPreferences()
    {
        if (!File.Exists(_settingsPath)) return new ChatPreferences(null, null, null);
        try
        {
            return JsonSerializer.Deserialize<ChatPreferences>(File.ReadAllText(_settingsPath)) ?? new ChatPreferences(null, null, null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            _report(exception, "Load AI chat preferences");
            return new ChatPreferences(null, null, null);
        }
    }

    private void SaveChatPreferences()
    {
        if (_provider.SelectedItem is not ProviderOption option) return;
        var preferences = new ChatPreferences(option.Key.ToString(), _model.Text.Trim(), _key.SelectedItem as string);
        try
        {
            string? directory = Path.GetDirectoryName(_settingsPath);
            if (directory is null) throw new InvalidOperationException("The AI chat settings path has no parent directory.");
            Directory.CreateDirectory(directory);
            File.WriteAllText(_settingsPath, JsonSerializer.Serialize(preferences));
            _preferences = preferences;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            _report(exception, "Save AI chat preferences");
        }
    }

    private static Button CreateButton(string label, EventHandler handler)
    {
        var button = new Button { Text = label, AutoSize = true };
        button.Click += handler;
        return button;
    }

    private static void SetSplitters(SplitContainer workspace, SplitContainer right)
    {
        if (workspace.Width > workspace.Panel1MinSize + workspace.Panel2MinSize + workspace.SplitterWidth)
            workspace.SplitterDistance = Math.Clamp((int)(workspace.ClientSize.Width * 0.30), workspace.Panel1MinSize,
                workspace.ClientSize.Width - workspace.Panel2MinSize - workspace.SplitterWidth);
        if (right.Height > right.Panel1MinSize + right.Panel2MinSize + right.SplitterWidth)
            right.SplitterDistance = Math.Clamp((int)(right.ClientSize.Height * 0.70), right.Panel1MinSize,
                right.ClientSize.Height - right.Panel2MinSize - right.SplitterWidth);
    }

    private void HandleProviderSelectionChanged()
    {
        bool wasLoading = _loadingSelections;
        _loadingSelections = true;
        try
        {
            PopulateModels();
            PopulateKeys();
        }
        finally { _loadingSelections = wasLoading; }
        if (!wasLoading) SaveChatPreferences();
    }

    private int SelectDefaultProvider()
    {
        if (!string.IsNullOrWhiteSpace(_preferences.ProviderId) && Enum.TryParse(_preferences.ProviderId, true, out AiProviderKey remembered))
        {
            for (int index = 0; index < _provider.Items.Count; index++)
                if (_provider.Items[index] is ProviderOption option && option.Key == remembered) return index;
        }
        try
        {
            IAiProviderSettings settings = _vault.Load();
            string? defaultProvider = settings.DefaultProviders.GetValueOrDefault(AiModelCapability.TextGeneration.ToString());
            if (!string.IsNullOrWhiteSpace(defaultProvider) && AiModelGroups.TryResolveRuntimeProvider(defaultProvider, out AiProviderKey provider))
            {
                for (int index = 0; index < _provider.Items.Count; index++)
                    if (_provider.Items[index] is ProviderOption option && option.Key == provider) return index;
            }
        }
        catch (Exception exception) { _report(exception, "Load AI chat provider selection"); }
        return _provider.Items.Count > 0 ? 0 : -1;
    }

    private void PopulateModels()
    {
        if (_provider.SelectedItem is not ProviderOption option) return;
        try
        {
            AiProviderVaultDocument document = _vault.LoadDocument();
            _model.Items.Clear();
            foreach (AiProviderVaultModel item in document.Models.Where(item =>
                (item.ProviderId.Equals(option.Key.ToString(), StringComparison.OrdinalIgnoreCase) ||
                 item.ProviderId.Equals(option.CredentialProviderName, StringComparison.OrdinalIgnoreCase)) &&
                item.ChatEnabled && item.Capabilities.HasFlag(AiModelCapability.TextGeneration) && !item.IsObsolete)
                .OrderBy(item => item.DisplayName, StringComparer.OrdinalIgnoreCase))
                _model.Items.Add(item.Id);
            IAiProviderSettings settings = _vault.Load();
            bool sameProvider = string.Equals(_preferences.ProviderId, option.Key.ToString(), StringComparison.OrdinalIgnoreCase);
            string? selected = sameProvider ? _preferences.ModelId : null;
            selected ??= settings.DefaultTextModels.GetValueOrDefault(option.Key.ToString()) ??
                settings.DefaultTextModels.GetValueOrDefault(option.CredentialProviderName);
            if (!string.IsNullOrWhiteSpace(selected)) _model.Text = selected;
            else if (_model.Items.Count > 0) _model.SelectedIndex = 0;
            _status.Text = _model.Items.Count > 0 ? $"{_model.Items.Count:N0} saved text models for {option.Name}" : $"Enter a model ID for {option.Name}";
        }
        catch (Exception exception) { _report(exception, "Load AI chat models"); }
    }

    private void PopulateKeys()
    {
        if (_provider.SelectedItem is not ProviderOption option) return;
        try
        {
            AiProviderVaultDocument document = _vault.LoadDocument();
            string[] names = document.Keys.Where(key =>
                    key.ProviderId.Equals(option.Key.ToString(), StringComparison.OrdinalIgnoreCase) ||
                    key.ProviderId.Equals(option.CredentialProviderName, StringComparison.OrdinalIgnoreCase) ||
                    (option.Key == AiProviderKey.OpenAI && key.ProviderId.Equals("ChatGPT", StringComparison.OrdinalIgnoreCase)))
                .Select(key => key.Name).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();
            _key.BeginUpdate();
            try
            {
                _key.Items.Clear();
                _key.Items.AddRange(names.Cast<object>().ToArray());
                bool sameProvider = string.Equals(_preferences.ProviderId, option.Key.ToString(), StringComparison.OrdinalIgnoreCase);
                string? selected = sameProvider ? _preferences.KeyName : null;
                selected ??= document.SelectedKeys.GetValueOrDefault(option.CredentialProviderName);
                if (selected is not null && _key.Items.Contains(selected)) _key.SelectedItem = selected;
                else if (_key.Items.Count > 0) _key.SelectedIndex = 0;
            }
            finally { _key.EndUpdate(); }
            _key.Enabled = _key.Items.Count > 0;
        }
        catch (Exception exception) { _report(exception, "Load AI chat API keys"); }
    }

    private async Task RefreshModelsAsync()
    {
        if (_provider.SelectedItem is not ProviderOption option) return;
        try
        {
            _status.Text = $"Refreshing {option.Name} models...";
            int count = await _catalog.RefreshProviderModelsAsync(option.Key.ToString(), _lifetime.Token);
            PopulateModels();
            _status.Text = $"Loaded {count:N0} live model(s) for {option.Name}.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception) { _report(exception, "Refresh AI chat models"); }
    }

    private void OpenAttachmentBrowser()
    {
        var browser = new FolderBrowserDocument(_layout, AddAttachment, _openFolder, _report,
            fileMenuFactory: path =>
            {
                var menu = new ContextMenuStrip();
                menu.Items.Add("Attach to chat", null, (_, _) => AddAttachment(path));
                menu.Items.Add("Open file document", null, (_, _) => _openFile(path));
                return menu;
            }, initialFolder: _getLastFolder(), folderSelectionChanged: _saveLastFolder)
            { MdiParent = MdiParent, Text = "Choose AI attachments" };
        _layout.RestoreAndTrack(browser, $"ChatAttachmentBrowser:{Guid.NewGuid():N}", sharedSizeKey: nameof(FolderBrowserDocument));
        browser.Show();
        browser.Activate();
    }

    private void AddDroppedFiles(DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is string[] files)
            foreach (string file in files.Where(File.Exists)) AddAttachment(file);
    }

    private void OnAttachmentMouseMove(object? sender, MouseEventArgs e)
    {
        if (_attachmentDragStarted || e.Button != MouseButtons.Left || _attachments.SelectedIndices.Count == 0) return;
        Rectangle dragBounds = new(_attachmentDragOrigin, Size.Empty);
        dragBounds.Inflate(SystemInformation.DragSize);
        if (dragBounds.Contains(e.Location)) return;
        string[] paths = _attachments.SelectedIndices.Cast<int>()
            .Where(index => index >= 0 && index < _attachedPaths.Count)
            .Select(index => _attachedPaths[index]).Where(File.Exists).ToArray();
        if (paths.Length == 0) return;
        _attachmentDragStarted = true;
        var data = new DataObject();
        data.SetData(DataFormats.FileDrop, paths);
        _attachments.DoDragDrop(data, DragDropEffects.Copy | DragDropEffects.Move);
    }

    private void OnFileTransferCompleted(object? sender, FileTransferCompletedEventArgs e)
    {
        HashSet<string> transferred = e.SourcePaths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (int index in Enumerable.Range(0, _attachedPaths.Count).Reverse())
        {
            if (!transferred.Contains(_attachedPaths[index]) || File.Exists(_attachedPaths[index])) continue;
            _attachedPaths.RemoveAt(index);
            _attachments.Items.RemoveAt(index);
        }
    }

    private void AddAttachment(string path)
    {
        try
        {
            string fullPath = Path.GetFullPath(path);
            if (!File.Exists(fullPath)) throw new FileNotFoundException("The selected attachment no longer exists.", fullPath);
            FileInfo info = new(fullPath);
            if (info.Length > MaximumAttachmentBytes) throw new InvalidDataException($"Each chat attachment must be 10 MB or smaller: {info.Name}");
            if (_attachedPaths.Contains(fullPath, StringComparer.OrdinalIgnoreCase)) return;
            _attachedPaths.Add(fullPath);
            _attachments.Items.Add($"{Path.GetFileName(fullPath)} ({FormatSize(info.Length)}) — {fullPath}");
            _attachments.SelectedIndex = _attachments.Items.Count - 1;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
        {
            _report(exception, "Attach file to AI chat");
        }
    }

    private void RemoveSelectedAttachment()
    {
        foreach (int index in _attachments.SelectedIndices.Cast<int>().OrderByDescending(index => index).ToArray())
        {
            _attachedPaths.RemoveAt(index);
            _attachments.Items.RemoveAt(index);
        }
    }

    private async Task SendAsync()
    {
        string question = _prompt.Text.Trim();
        if (question.Length == 0) { _status.Text = "Enter a message first."; return; }
        if (_provider.SelectedItem is not ProviderOption selectedProvider) { _status.Text = "Select a configured provider."; return; }
        string modelId = _model.Text.Trim();
        if (modelId.Length == 0) { _status.Text = "Select or enter a model ID."; return; }
        string[] attachments = [.. _attachedPaths];
        SaveChatPreferences();
        string selectedKeyName = _key.SelectedItem as string ?? "default";
        _send.Enabled = false;
        _prompt.Clear();
        _conversation.AppendText($"You: {question}{Environment.NewLine}{Environment.NewLine}");
        foreach (string path in attachments) _conversation.AppendText($"Attached: {Path.GetFileName(path)}{Environment.NewLine}");
        _conversation.AppendText("Assistant: working…" + Environment.NewLine);
        _status.Text = "Queued AI chat request...";
        try
        {
            string response = await _tasks.Enqueue("Browser AI chat", async context =>
            {
                string prompt = await BuildPromptAsync(question, attachments, context.CancellationToken).ConfigureAwait(false);
                (byte[]? image, string? audioPath) = await LoadMediaAttachmentAsync(attachments, context.CancellationToken).ConfigureAwait(false);
                IAiProviderDefinition definition = AiProviderRegistry.Get(selectedProvider.Key);
                IAiProviderSettings credentials = _vault.Load();
                credentials.SelectedProviderApiKeys[definition.CredentialProviderName] = selectedKeyName;
                context.SetProviderMetadata(selectedProvider.Key.ToString(), modelId, selectedKeyName);
                if (image is not null)
                    return await definition.GenerateResponseAsync(credentials, modelId, GetSystemInstructions(), prompt,
                        imageBytes: image, cancellationToken: context.CancellationToken).ConfigureAwait(false);
                if (audioPath is not null)
                {
                    byte[] audio = await File.ReadAllBytesAsync(audioPath, context.CancellationToken).ConfigureAwait(false);
                    string mediaType = Path.GetExtension(audioPath).ToLowerInvariant() switch
                    {
                        ".wav" => "audio/wav",
                        ".mp3" => "audio/mpeg",
                        ".m4a" => "audio/mp4",
                        ".ogg" => "audio/ogg",
                        ".flac" => "audio/flac",
                        ".aac" => "audio/aac",
                        _ => "application/octet-stream"
                    };
                    return await definition.GenerateResponseWithAudioAsync(credentials, modelId,
                        GetSystemInstructions(), prompt, audio, mediaType, context.CancellationToken).ConfigureAwait(false);
                }
                return await definition.GenerateResponseAsync(credentials, modelId,
                    GetSystemInstructions(), prompt, cancellationToken: context.CancellationToken).ConfigureAwait(false);
            }, _lifetime.Token);
            _latestResponse = response;
            int marker = _conversation.Text.LastIndexOf("Assistant: working…", StringComparison.Ordinal);
            if (marker >= 0) _conversation.Text = _conversation.Text[..marker];
            _conversation.AppendText($"Assistant: {response}{Environment.NewLine}{Environment.NewLine}");
            _status.Text = "AI response received.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { _status.Text = "AI request cancelled because the chat document closed."; }
        catch (Exception exception)
        {
            _status.Text = $"AI request failed: {exception.Message}";
            _report(exception, "Run Browser AI chat");
        }
        finally { if (!IsDisposed) _send.Enabled = true; }
    }

    private static async Task<string> BuildPromptAsync(string question, IReadOnlyList<string> attachments, CancellationToken cancellationToken)
    {
        var prompt = new StringBuilder(question);
        long totalBytes = 0;
        foreach (string path in attachments)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var info = new FileInfo(path);
            if (!info.Exists) throw new FileNotFoundException("A chat attachment no longer exists.", path);
            totalBytes += info.Length;
            if (totalBytes > 20L * MaximumAttachmentBytes) throw new InvalidDataException("Combined chat attachments cannot exceed 20 MB.");
            if (!TextExtensions.Contains(info.Extension)) continue;
            if (info.Length > MaximumAttachmentBytes) throw new InvalidDataException($"Text attachment exceeds 10 MB: {info.Name}");
            string content = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            if (content.Length > MaximumTextCharacters) content = content[..MaximumTextCharacters] + Environment.NewLine + "[File content truncated at 500,000 characters.]";
            prompt.AppendLine().AppendLine().Append("Attached file ").Append(info.Name).AppendLine(":").AppendLine("```").Append(content).AppendLine().Append("```");
        }
        return prompt.ToString();
    }

    private static async Task<(byte[]? Image, string? AudioPath)> LoadMediaAttachmentAsync(IReadOnlyList<string> attachments, CancellationToken cancellationToken)
    {
        string[] images = attachments.Where(path => ImageExtensions.Contains(Path.GetExtension(path))).ToArray();
        string[] audio = attachments.Where(path => AudioExtensions.Contains(Path.GetExtension(path))).ToArray();
        if (images.Length > 1 || audio.Length > 1 || (images.Length > 0 && audio.Length > 0))
            throw new InvalidDataException("Attach at most one image or one audio file per AI request.");
        if (images.Length == 1)
        {
            byte[] imageBytes = await File.ReadAllBytesAsync(images[0], cancellationToken).ConfigureAwait(false);
            using var stream = new MemoryStream(imageBytes);
            using Image source = Image.FromStream(stream, useEmbeddedColorManagement: true, validateImageData: true);
            using var png = new MemoryStream();
            source.Save(png, ImageFormat.Png);
            return (png.ToArray(), null);
        }
        return (null, audio.SingleOrDefault());
    }

    private static string GetSystemInstructions() =>
        "You are KatjeCompiler's file-assisted AI chat. Use only the user's message and explicitly attached file content. Clearly distinguish facts from inference. You may draft Markdown reports when requested. Do not expose credentials, private reasoning, or claim to have performed file operations. Never execute external actions or modify files.";

    private void SaveReport()
    {
        if (string.IsNullOrWhiteSpace(_latestResponse)) { _status.Text = "There is no AI response to save yet."; return; }
        try
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Katje", "KatjeCompiler", "Reports");
            Directory.CreateDirectory(folder);
            string baseName = $"KatjeCompiler AI Report {DateTime.Now:yyyyMMdd-HHmmss}.md";
            string path = CreateReportWithoutOverwrite(folder, baseName, _latestResponse);
            _documents.OpenFile(this, path, _layout, _report);
            _status.Text = $"Markdown report saved to {path}";
        }
        catch (Exception exception) { _report(exception, "Save AI Markdown report"); }
    }

    private static string CreateReportWithoutOverwrite(string folder, string fileName, string content)
    {
        string name = Path.GetFileNameWithoutExtension(fileName);
        for (int suffix = 1; ; suffix++)
        {
            string candidateName = suffix == 1 ? fileName : $"{name} ({suffix}).md";
            string path = Path.Combine(folder, candidateName);
            try
            {
                using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                using var writer = new StreamWriter(stream, new UTF8Encoding(false));
                writer.Write(content);
                return path;
            }
            catch (IOException) when (File.Exists(path)) { }
        }
    }

    private static string FormatSize(long length) => length >= 1024L * 1024 * 1024 ? $"{length / (1024d * 1024 * 1024):N2} GB" :
        length >= 1024L * 1024 ? $"{length / (1024d * 1024):N2} MB" : length >= 1024 ? $"{length / 1024d:N1} KB" : $"{length:N0} B";
}
