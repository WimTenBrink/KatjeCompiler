namespace KatjeCompiler.Forms;

using KatjeCompiler.AI;
using KatjeCompiler.AI.Services.Providers;

public sealed class AiProviderManagementDocument : Form
{
    private readonly AiProviderVaultService _vault;
    private readonly AiModelCatalogService _catalog;
    private readonly AiTaskQueueService _tasks;
    private readonly Action<Exception, string> _report;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly ListBox _providers = new() { Dock = DockStyle.Fill, DisplayMember = nameof(AiProviderVaultProvider.Name) };
    private readonly PropertyGrid _providerDetails = new() { Dock = DockStyle.Fill, HelpVisible = true, ToolbarVisible = false };
    private readonly ComboBox _modelProvider = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
    private readonly ListBox _models = new() { Dock = DockStyle.Fill };
    private readonly PropertyGrid _modelDetails = new() { Dock = DockStyle.Fill, HelpVisible = true, ToolbarVisible = false };
    private readonly ComboBox _keyProvider = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
    private readonly ListBox _keys = new() { Dock = DockStyle.Fill };
    private readonly Label _keyInfo = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(12), Text = "Key values are encrypted and never displayed here." };
    private readonly ComboBox _defaultText = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly ComboBox _defaultVision = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly ComboBox _defaultImage = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly ToolStripStatusLabel _status = new("Loading AI settings...") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private AiProviderVaultDocument? _document;
    private bool _binding;
    private bool _dirty;
    private bool _allowClose;

    public AiProviderManagementDocument(AiProviderVaultService vault, AiModelCatalogService catalog,
        AiTaskQueueService tasks, Action<Exception, string> exceptionReporter)
    {
        _vault = vault ?? throw new ArgumentNullException(nameof(vault));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _tasks = tasks ?? throw new ArgumentNullException(nameof(tasks));
        _report = exceptionReporter ?? throw new ArgumentNullException(nameof(exceptionReporter));
        Text = "AI Providers, Models & Keys";
        Size = new Size(1100, 760);
        MinimumSize = new Size(800, 560);

        _providers.SelectedIndexChanged += (_, _) => _providerDetails.SelectedObject = _providers.SelectedItem;
        _providerDetails.PropertyValueChanged += (_, _) => MarkDirty("Provider settings changed.");
        _modelDetails.PropertyValueChanged += (_, _) => MarkDirty("Model settings changed.");
        _modelProvider.SelectedIndexChanged += (_, _) => RefreshModels();
        _models.SelectedIndexChanged += (_, _) => _modelDetails.SelectedObject = (_models.SelectedItem as ModelChoice)?.Model;
        _keyProvider.SelectedIndexChanged += (_, _) => RefreshKeys();

        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(CreateProvidersPage());
        tabs.TabPages.Add(CreateModelsPage());
        tabs.TabPages.Add(CreateKeysPage());
        tabs.TabPages.Add(CreateDefaultsPage());
        var status = new StatusStrip();
        status.Items.Add(_status);
        Controls.Add(tabs);
        Controls.Add(status);
        Shown += async (_, _) => await LoadDocumentAsync();
        FormClosing += OnFormClosing;
        FormClosed += (_, _) =>
        {
            _lifetime.Cancel();
            _lifetime.Dispose();
        };
    }

    private TabPage CreateProvidersPage()
    {
        var page = new TabPage("Providers");
        var split = new SplitContainer { Size = new Size(1100, 620), Dock = DockStyle.Fill, Panel1MinSize = 180, Panel2MinSize = 340, SplitterDistance = 300 };
        split.Panel1.Controls.Add(_providers);
        split.Panel2.Controls.Add(_providerDetails);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(6) };
        buttons.Controls.AddRange([
            CreateButton("Add", (_, _) => AddProvider()),
            CreateButton("Edit", (_, _) => EditProvider()),
            CreateButton("Remove", (_, _) => RemoveProvider()),
            CreateButton("Save", async (_, _) => await SaveDocumentAsync("Save AI provider settings"))
        ]);
        var note = new Label { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(8), Text = "Runtime adapters are built in; custom provider records are configuration only unless a matching adapter is available." };
        page.Controls.Add(split);
        page.Controls.Add(note);
        page.Controls.Add(buttons);
        return page;
    }

    private TabPage CreateModelsPage()
    {
        var page = new TabPage("Models");
        var left = new Panel { Dock = DockStyle.Fill };
        var right = new Panel { Dock = DockStyle.Fill };
        left.Controls.Add(_models);
        left.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 38, Padding = new Padding(6), Controls = { _modelProvider } });
        right.Controls.Add(_modelDetails);
        var split = new SplitContainer { Size = new Size(1100, 620), Dock = DockStyle.Fill, Panel1MinSize = 320, Panel2MinSize = 280, SplitterDistance = 480 };
        split.Panel1.Controls.Add(left);
        split.Panel2.Controls.Add(right);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(6), WrapContents = true };
        buttons.Controls.AddRange([
            CreateButton("Add model", (_, _) => AddModel()),
            CreateButton("Edit model", (_, _) => EditModel()),
            CreateButton("Remove model", (_, _) => RemoveModel()),
            CreateButton("Refresh provider models", async (_, _) => await RefreshProviderModelsAsync()),
            CreateButton("Set text default", async (_, _) => await SetModelDefaultAsync(AiModelCapability.TextGeneration)),
            CreateButton("Set vision default", async (_, _) => await SetModelDefaultAsync(AiModelCapability.ImageInput)),
            CreateButton("Set image default", async (_, _) => await SetModelDefaultAsync(AiModelCapability.ImageGeneration)),
            CreateButton("Save", async (_, _) => await SaveDocumentAsync("Save AI model settings"))
        ]);
        page.Controls.Add(split);
        page.Controls.Add(buttons);
        return page;
    }

    private TabPage CreateKeysPage()
    {
        var page = new TabPage("Keys");
        var panel = new Panel { Dock = DockStyle.Fill };
        panel.Controls.Add(_keys);
        panel.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 38, Padding = new Padding(6), Controls = { _keyProvider } });
        var split = new SplitContainer { Size = new Size(1100, 620), Dock = DockStyle.Fill, Panel1MinSize = 320, Panel2MinSize = 240, SplitterDistance = 480 };
        split.Panel1.Controls.Add(panel);
        split.Panel2.Controls.Add(_keyInfo);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(6) };
        buttons.Controls.AddRange([
            CreateButton("Add key", (_, _) => AddKey()),
            CreateButton("Replace key value", (_, _) => EditKey()),
            CreateButton("Remove key", (_, _) => RemoveKey()),
            CreateButton("Use selected key", async (_, _) => await SelectKeyAsync()),
            CreateButton("Save", async (_, _) => await SaveDocumentAsync("Save AI key settings"))
        ]);
        page.Controls.Add(split);
        page.Controls.Add(buttons);
        return page;
    }

    private TabPage CreateDefaultsPage()
    {
        var page = new TabPage("Defaults");
        var layout = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(14), ColumnCount = 2, RowCount = 4 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddDefaultRow(layout, 0, "Text generation", _defaultText);
        AddDefaultRow(layout, 1, "Vision / image input", _defaultVision);
        AddDefaultRow(layout, 2, "Image generation", _defaultImage);
        var save = CreateButton("Save provider defaults", async (_, _) => await SaveDefaultsAsync());
        layout.Controls.Add(save, 1, 3);
        page.Controls.Add(layout);
        return page;
    }

    private static void AddDefaultRow(TableLayoutPanel layout, int row, string label, ComboBox selector)
    {
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(4, 9, 12, 9) }, 0, row);
        layout.Controls.Add(selector, 1, row);
    }

    private async Task<bool> LoadDocumentAsync()
    {
        try
        {
            SetBusy(true, "Loading encrypted AI settings...");
            _document = await _tasks.Enqueue("Load AI provider settings", context =>
            {
                context.ReportProgress("Reading the current user's encrypted provider vault.");
                return Task.FromResult(_vault.LoadDocument());
            }, _lifetime.Token);
            BindDocument();
            _dirty = false;
            _status.Text = $"Loaded {_document.Providers.Count} providers, {_document.Models.Count} models, and {_document.Keys.Count} named keys.";
            return true;
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { return false; }
        catch (Exception exception)
        {
            _status.Text = "Unable to load AI provider settings.";
            _report(exception, "Load AI provider settings");
            return false;
        }
        finally { SetBusy(false); }
    }

    private void BindDocument()
    {
        if (_document is null) return;
        _binding = true;
        try
        {
            _providers.BeginUpdate();
            _providers.Items.Clear();
            _providers.Items.AddRange(_document.Providers.OrderBy(provider => provider.Name, StringComparer.OrdinalIgnoreCase).Cast<object>().ToArray());
            _providers.SelectedIndex = _providers.Items.Count > 0 ? 0 : -1;
            _providers.EndUpdate();
            BindProviderSelector(_modelProvider);
            BindProviderSelector(_keyProvider);
            BindProviderSelector(_defaultText);
            BindProviderSelector(_defaultVision);
            BindProviderSelector(_defaultImage);
            SelectDefault(_defaultText, _document.DefaultProviders.GetValueOrDefault(AiModelCapability.TextGeneration.ToString()));
            SelectDefault(_defaultVision, _document.DefaultProviders.GetValueOrDefault(AiModelCapability.ImageInput.ToString()));
            SelectDefault(_defaultImage, _document.DefaultProviders.GetValueOrDefault(AiModelCapability.ImageGeneration.ToString()));
        }
        finally { _binding = false; }
        RefreshModels();
        RefreshKeys();
    }

    private void BindProviderSelector(ComboBox selector)
    {
        selector.BeginUpdate();
        selector.DataSource = null;
        selector.DisplayMember = nameof(AiProviderVaultProvider.Name);
        selector.DataSource = _document!.Providers.OrderBy(provider => provider.Name, StringComparer.OrdinalIgnoreCase).ToList();
        if (selector.Items.Count > 0) selector.SelectedIndex = 0;
        selector.EndUpdate();
    }

    private static void SelectDefault(ComboBox selector, string? providerId)
    {
        if (providerId is null) return;
        for (int index = 0; index < selector.Items.Count; index++)
        {
            if (selector.Items[index] is AiProviderVaultProvider provider &&
                string.Equals(provider.Id, providerId, StringComparison.OrdinalIgnoreCase))
            {
                selector.SelectedIndex = index;
                return;
            }
        }
    }

    private void RefreshModels()
    {
        if (_binding || _document is null) return;
        string? providerId = (_modelProvider.SelectedItem as AiProviderVaultProvider)?.Id;
        AiProviderVaultModel[] models = _document.Models.Where(model => string.Equals(model.ProviderId, providerId, StringComparison.OrdinalIgnoreCase))
            .OrderBy(model => model.Id, StringComparer.OrdinalIgnoreCase).ToArray();
        _models.BeginUpdate();
        _models.Items.Clear();
        _models.Items.AddRange(models.Select(model => (object)new ModelChoice(model)).ToArray());
        if (_models.Items.Count > 0) _models.SelectedIndex = 0;
        _models.EndUpdate();
    }

    private void RefreshKeys()
    {
        if (_document is null) return;
        string? providerId = (_keyProvider.SelectedItem as AiProviderVaultProvider)?.Id;
        string? selected = _document.SelectedKeys.GetValueOrDefault(providerId ?? string.Empty);
        _keys.BeginUpdate();
        _keys.Items.Clear();
        foreach (AiProviderVaultKey key in _document.Keys.Where(key => string.Equals(key.ProviderId, providerId, StringComparison.OrdinalIgnoreCase))
                     .OrderBy(key => key.Name, StringComparer.OrdinalIgnoreCase))
            _keys.Items.Add(new KeyChoice(key, string.Equals(key.Name, selected, StringComparison.OrdinalIgnoreCase)));
        if (_keys.Items.Count > 0) _keys.SelectedIndex = 0;
        _keys.EndUpdate();
        _keyInfo.Text = "Key values are DPAPI-protected for this Windows user and are never displayed. Blank replacement values leave an existing secret unchanged.";
    }

    private void AddProvider()
    {
        if (_document is null) return;
        var provider = new AiProviderVaultProvider();
        if (ShowEditor("Add AI provider", provider))
        {
            _document.Providers.Add(provider);
            BindDocument();
            MarkDirty("Provider added.");
        }
    }

    private void EditProvider()
    {
        if (_providers.SelectedItem is not AiProviderVaultProvider provider) return;
        var edited = CloneProvider(provider);
        if (!ShowEditor("Edit AI provider", edited)) return;
        if (_document!.Providers.Any(item => !ReferenceEquals(item, provider) &&
                string.Equals(item.Id, edited.Id, StringComparison.OrdinalIgnoreCase)))
        {
            _status.Text = $"Provider ID '{edited.Id}' is already in use.";
            return;
        }
        string oldId = provider.Id;
        CopyProvider(edited, provider);
        if (!string.Equals(oldId, provider.Id, StringComparison.OrdinalIgnoreCase)) RenameProviderReferences(oldId, provider.Id);
        BindDocument();
        MarkDirty("Provider edited.");
    }

    private void RemoveProvider()
    {
        if (_document is null || _providers.SelectedItem is not AiProviderVaultProvider provider) return;
        if (MessageBox.Show(this, $"Remove '{provider.Name}' and all of its models and named keys? This cannot be undone after saving.",
                "Remove AI provider", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        _document.Providers.Remove(provider);
        _document.Models.RemoveAll(model => string.Equals(model.ProviderId, provider.Id, StringComparison.OrdinalIgnoreCase));
        _document.Keys.RemoveAll(key => string.Equals(key.ProviderId, provider.Id, StringComparison.OrdinalIgnoreCase));
        _document.SelectedKeys.Remove(provider.Id);
        RemoveProviderDefaults(provider.Id);
        BindDocument();
        MarkDirty("Provider and related data removed.");
    }

    private void AddModel()
    {
        if (_document is null || _modelProvider.SelectedItem is not AiProviderVaultProvider provider) return;
        var model = new AiProviderVaultModel { ProviderId = provider.Id, DisplayName = string.Empty };
        if (!ShowEditor("Add AI model", model)) return;
        _document.Models.Add(model);
        RefreshModels();
        _models.SelectedItem = _models.Items.Cast<object>().OfType<ModelChoice>().FirstOrDefault(item => ReferenceEquals(item.Model, model));
        MarkDirty("Model added.");
    }

    private void EditModel()
    {
        if (_document is null || _models.SelectedItem is not ModelChoice choice) return;
        var edited = CloneModel(choice.Model);
        if (!ShowEditor("Edit AI model", edited)) return;
        if (_document!.Models.Any(item => !ReferenceEquals(item, choice.Model) &&
                string.Equals(item.ProviderId, edited.ProviderId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(item.Id, edited.Id, StringComparison.OrdinalIgnoreCase)))
        {
            _status.Text = $"Model ID '{edited.Id}' is already in use for that provider.";
            return;
        }
        string oldProviderId = choice.Model.ProviderId;
        string oldModelId = choice.Model.Id;
        CopyModel(edited, choice.Model);
        if (!string.Equals(oldProviderId, choice.Model.ProviderId, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(oldModelId, choice.Model.Id, StringComparison.OrdinalIgnoreCase))
            RenameModelReferences(oldProviderId, oldModelId, choice.Model.ProviderId, choice.Model.Id);
        RefreshModels();
        MarkDirty("Model edited.");
    }

    private void RemoveModel()
    {
        if (_document is null || _models.SelectedItem is not ModelChoice choice) return;
        if (MessageBox.Show(this, $"Remove model '{choice.Model.Id}'?", "Remove AI model", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        _document.Models.Remove(choice.Model);
        RemoveModelDefaults(choice.Model.ProviderId, choice.Model.Id);
        RefreshModels();
        MarkDirty("Model removed.");
    }

    private async Task RefreshProviderModelsAsync()
    {
        if (_modelProvider.SelectedItem is not AiProviderVaultProvider provider) return;
        try
        {
            if (_dirty && !await SaveDocumentAsync("Save AI provider changes before refreshing models")) return;
            SetBusy(true, $"Refreshing models for {provider.Name}...");
            int count = await _tasks.Enqueue($"Refresh models: {provider.Name}", context =>
            {
                context.ReportProgress($"Retrieving model catalog for {provider.Name}.");
                return _catalog.RefreshProviderModelsAsync(provider.Id, context.CancellationToken);
            }, _lifetime.Token);
            if (!await LoadDocumentAsync()) return;
            _status.Text = $"Refreshed {count} models for {provider.Name}.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception)
        {
            _status.Text = $"Model refresh failed for {provider.Name}.";
            _report(exception, $"Refresh models for {provider.Name}");
        }
        finally { SetBusy(false); }
    }

    private async Task SetModelDefaultAsync(AiModelCapability capability)
    {
        if (_document is null || _models.SelectedItem is not ModelChoice choice) return;
        if (!choice.Model.Capabilities.HasFlag(capability))
        {
            _status.Text = $"The selected model does not support {capability}.";
            return;
        }
        Dictionary<string, string> defaults = capability switch
        {
            AiModelCapability.TextGeneration => _document.DefaultTextModels,
            AiModelCapability.ImageInput => _document.DefaultVisionModels,
            AiModelCapability.ImageGeneration => _document.DefaultImageModels,
            _ => throw new ArgumentOutOfRangeException(nameof(capability))
        };
        defaults[choice.Model.ProviderId] = choice.Model.Id;
        MarkDirty($"{capability} model default changed.");
        await SaveDocumentAsync($"Set {capability} model default");
    }

    private void AddKey()
    {
        if (_document is null || _keyProvider.SelectedItem is not AiProviderVaultProvider provider) return;
        using var editor = new KeyEditorForm(provider.Name, string.Empty, requireValue: true);
        if (editor.ShowDialog(this) != DialogResult.OK) return;
        if (_document.Keys.Any(key => string.Equals(key.ProviderId, provider.Id, StringComparison.OrdinalIgnoreCase) &&
                                      string.Equals(key.Name, editor.KeyName, StringComparison.OrdinalIgnoreCase)))
        {
            _status.Text = "A key with that name already exists for this provider.";
            return;
        }
        _document.Keys.Add(new AiProviderVaultKey { ProviderId = provider.Id, Name = editor.KeyName, Value = editor.Secret });
        _document.SelectedKeys[provider.Id] = editor.KeyName;
        RefreshKeys();
        MarkDirty("Key added.");
    }

    private void EditKey()
    {
        if (_keys.SelectedItem is not KeyChoice choice || _keyProvider.SelectedItem is not AiProviderVaultProvider provider) return;
        using var editor = new KeyEditorForm(provider.Name, choice.Key.Name, requireValue: false);
        if (editor.ShowDialog(this) != DialogResult.OK) return;
        if (_document!.Keys.Any(key => !ReferenceEquals(key, choice.Key) &&
                string.Equals(key.ProviderId, provider.Id, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(key.Name, editor.KeyName, StringComparison.OrdinalIgnoreCase)))
        {
            _status.Text = $"A key named '{editor.KeyName}' already exists for this provider.";
            return;
        }
        string oldName = choice.Key.Name;
        choice.Key.Name = editor.KeyName;
        if (!string.IsNullOrEmpty(editor.Secret)) choice.Key.Value = editor.Secret;
        if (string.Equals(_document.SelectedKeys.GetValueOrDefault(provider.Id), oldName, StringComparison.OrdinalIgnoreCase))
            _document.SelectedKeys[provider.Id] = editor.KeyName;
        RefreshKeys();
        MarkDirty("Key updated.");
    }

    private void RemoveKey()
    {
        if (_document is null || _keys.SelectedItem is not KeyChoice choice || _keyProvider.SelectedItem is not AiProviderVaultProvider provider) return;
        if (MessageBox.Show(this, $"Remove named key '{choice.Key.Name}'?", "Remove AI key", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        _document.Keys.Remove(choice.Key);
        if (string.Equals(_document.SelectedKeys.GetValueOrDefault(provider.Id), choice.Key.Name, StringComparison.OrdinalIgnoreCase))
            _document.SelectedKeys.Remove(provider.Id);
        RefreshKeys();
        MarkDirty("Key removed.");
    }

    private async Task SelectKeyAsync()
    {
        if (_document is null || _keys.SelectedItem is not KeyChoice choice || _keyProvider.SelectedItem is not AiProviderVaultProvider provider) return;
        _document.SelectedKeys[provider.Id] = choice.Key.Name;
        RefreshKeys();
        MarkDirty("Selected key changed.");
        await SaveDocumentAsync("Select AI provider key");
    }

    private async Task SaveDefaultsAsync()
    {
        if (_document is null) return;
        SaveProviderDefault(_defaultText.SelectedItem as AiProviderVaultProvider, AiModelCapability.TextGeneration);
        SaveProviderDefault(_defaultVision.SelectedItem as AiProviderVaultProvider, AiModelCapability.ImageInput);
        SaveProviderDefault(_defaultImage.SelectedItem as AiProviderVaultProvider, AiModelCapability.ImageGeneration);
        MarkDirty("Provider defaults changed.");
        await SaveDocumentAsync("Save AI provider defaults");
    }

    private void SaveProviderDefault(AiProviderVaultProvider? provider, AiModelCapability capability)
    {
        if (provider is null) _document!.DefaultProviders.Remove(capability.ToString());
        else _document!.DefaultProviders[capability.ToString()] = provider.Id;
    }

    private async Task<bool> SaveDocumentAsync(string action)
    {
        if (_document is null) return false;
        try
        {
            SetBusy(true, "Saving encrypted AI settings...");
            await _tasks.Enqueue(action, context =>
            {
                context.ReportProgress("Validating and protecting provider settings.");
                _vault.SaveDocument(_document);
                return Task.FromResult(true);
            }, _lifetime.Token);
            _dirty = false;
            _status.Text = "AI provider settings saved.";
            return true;
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { return false; }
        catch (Exception exception)
        {
            _status.Text = "Unable to save AI provider settings.";
            _report(exception, action);
            return false;
        }
        finally { SetBusy(false); }
    }

    private void MarkDirty(string status)
    {
        _dirty = true;
        _status.Text = $"{status} Save to persist the change.";
    }

    private async void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_allowClose || !_dirty) return;
        e.Cancel = true;
        DialogResult result = MessageBox.Show(this, "Save changes to AI providers, models, keys, or defaults before closing?",
            "Unsaved AI settings", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
        if (result == DialogResult.Cancel) return;
        if (result == DialogResult.Yes && !await SaveDocumentAsync("Save AI settings before closing")) return;
        _allowClose = true;
        Close();
    }

    private void RenameProviderReferences(string oldId, string newId)
    {
        foreach (AiProviderVaultModel model in _document!.Models.Where(model => string.Equals(model.ProviderId, oldId, StringComparison.OrdinalIgnoreCase)))
            model.ProviderId = newId;
        foreach (AiProviderVaultKey key in _document.Keys.Where(key => string.Equals(key.ProviderId, oldId, StringComparison.OrdinalIgnoreCase)))
            key.ProviderId = newId;
        RenameDictionaryKey(_document.SelectedKeys, oldId, newId);
        RenameDictionaryKey(_document.DefaultTextModels, oldId, newId);
        RenameDictionaryKey(_document.DefaultVisionModels, oldId, newId);
        RenameDictionaryKey(_document.DefaultImageModels, oldId, newId);
        foreach (string key in _document.DefaultProviders.Where(pair => string.Equals(pair.Value, oldId, StringComparison.OrdinalIgnoreCase)).Select(pair => pair.Key).ToArray())
            _document.DefaultProviders[key] = newId;
        foreach (AiTaskProviderSelection selection in _document.TaskDefaults.Values.Where(selection => string.Equals(selection.ProviderId, oldId, StringComparison.OrdinalIgnoreCase)))
            selection.ProviderId = newId;
    }

    private void RenameModelReferences(string oldProviderId, string oldModelId, string newProviderId, string newModelId)
    {
        foreach (Dictionary<string, string> defaults in new[] { _document!.DefaultTextModels, _document.DefaultVisionModels, _document.DefaultImageModels })
            if (defaults.TryGetValue(oldProviderId, out string? current) && string.Equals(current, oldModelId, StringComparison.OrdinalIgnoreCase))
            {
                defaults.Remove(oldProviderId);
                defaults[newProviderId] = newModelId;
            }
        foreach (AiTaskProviderSelection selection in _document.TaskDefaults.Values.Where(selection =>
                     string.Equals(selection.ProviderId, oldProviderId, StringComparison.OrdinalIgnoreCase) &&
                     string.Equals(selection.ModelId, oldModelId, StringComparison.OrdinalIgnoreCase)))
        {
            selection.ProviderId = newProviderId;
            selection.ModelId = newModelId;
        }
    }

    private static void RenameDictionaryKey(Dictionary<string, string> values, string oldKey, string newKey)
    {
        if (!values.Remove(oldKey, out string? value)) return;
        values[newKey] = value;
    }

    private void RemoveProviderDefaults(string providerId)
    {
        foreach (Dictionary<string, string> defaults in new[] { _document!.DefaultTextModels, _document.DefaultVisionModels, _document.DefaultImageModels })
            defaults.Remove(providerId);
        foreach (string key in _document.DefaultProviders.Where(pair => string.Equals(pair.Value, providerId, StringComparison.OrdinalIgnoreCase)).Select(pair => pair.Key).ToArray())
            _document.DefaultProviders.Remove(key);
        foreach (string key in _document.TaskDefaults.Where(pair => string.Equals(pair.Value.ProviderId, providerId, StringComparison.OrdinalIgnoreCase)).Select(pair => pair.Key).ToArray())
            _document.TaskDefaults.Remove(key);
    }

    private void RemoveModelDefaults(string providerId, string modelId)
    {
        foreach (Dictionary<string, string> defaults in new[] { _document!.DefaultTextModels, _document.DefaultVisionModels, _document.DefaultImageModels })
            if (defaults.TryGetValue(providerId, out string? current) && string.Equals(current, modelId, StringComparison.OrdinalIgnoreCase)) defaults.Remove(providerId);
        foreach (string key in _document.TaskDefaults.Where(pair => string.Equals(pair.Value.ProviderId, providerId, StringComparison.OrdinalIgnoreCase) &&
                     string.Equals(pair.Value.ModelId, modelId, StringComparison.OrdinalIgnoreCase)).Select(pair => pair.Key).ToArray())
            _document.TaskDefaults.Remove(key);
    }

    private void SetBusy(bool busy, string? status = null)
    {
        if (status is not null) _status.Text = status;
        foreach (Control control in Controls)
            if (control is not StatusStrip) control.Enabled = !busy;
    }

    private static Button CreateButton(string text, EventHandler click)
    {
        var button = new Button { Text = text, AutoSize = true };
        button.Click += click;
        return button;
    }

    private static bool ShowEditor(string title, object value)
    {
        using var form = new PropertyEditorForm(title, value);
        return form.ShowDialog() == DialogResult.OK;
    }

    private static AiProviderVaultProvider CloneProvider(AiProviderVaultProvider source) => new()
    {
        Id = source.Id, Name = source.Name, Endpoint = source.Endpoint, ModelsEndpoint = source.ModelsEndpoint,
        Enabled = source.Enabled, SupportsFreeUsage = source.SupportsFreeUsage, SupportsPaidUsage = source.SupportsPaidUsage,
        AuthenticationMode = source.AuthenticationMode, WebsiteUrl = source.WebsiteUrl, LoginUrl = source.LoginUrl,
        FreeUsageDetails = source.FreeUsageDetails, PaidUsageDetails = source.PaidUsageDetails,
        ApiCompatibility = source.ApiCompatibility, SourceUrls = [.. source.SourceUrls]
    };

    private static void CopyProvider(AiProviderVaultProvider source, AiProviderVaultProvider target)
    {
        target.Id = source.Id; target.Name = source.Name; target.Endpoint = source.Endpoint; target.ModelsEndpoint = source.ModelsEndpoint;
        target.Enabled = source.Enabled; target.SupportsFreeUsage = source.SupportsFreeUsage; target.SupportsPaidUsage = source.SupportsPaidUsage;
        target.AuthenticationMode = source.AuthenticationMode; target.WebsiteUrl = source.WebsiteUrl; target.LoginUrl = source.LoginUrl;
        target.FreeUsageDetails = source.FreeUsageDetails; target.PaidUsageDetails = source.PaidUsageDetails; target.ApiCompatibility = source.ApiCompatibility;
        target.SourceUrls = [.. source.SourceUrls];
    }

    private static AiProviderVaultModel CloneModel(AiProviderVaultModel source) => new()
    {
        ProviderId = source.ProviderId, Id = source.Id, DisplayName = source.DisplayName, Details = source.Details,
        Capabilities = source.Capabilities, ChatEnabled = source.ChatEnabled, IsObsolete = source.IsObsolete,
        IsFavorite = source.IsFavorite, ProviderCreatedUtc = source.ProviderCreatedUtc, AddedUtc = source.AddedUtc
    };

    private static void CopyModel(AiProviderVaultModel source, AiProviderVaultModel target)
    {
        target.ProviderId = source.ProviderId; target.Id = source.Id; target.DisplayName = source.DisplayName; target.Details = source.Details;
        target.Capabilities = source.Capabilities; target.ChatEnabled = source.ChatEnabled; target.IsObsolete = source.IsObsolete;
        target.IsFavorite = source.IsFavorite; target.ProviderCreatedUtc = source.ProviderCreatedUtc; target.AddedUtc = source.AddedUtc;
    }

    private sealed record ModelChoice(AiProviderVaultModel Model)
    {
        public override string ToString() => $"{Model.Id} - {Model.DisplayName}";
    }

    private sealed record KeyChoice(AiProviderVaultKey Key, bool IsSelected)
    {
        public string DisplayName { get; } = IsSelected ? $"{Key.Name} (selected)" : Key.Name;
        public override string ToString() => DisplayName;
    }

    private sealed class PropertyEditorForm : Form
    {
        public PropertyEditorForm(string title, object value)
        {
            Text = title;
            Width = 720;
            Height = 620;
            StartPosition = FormStartPosition.CenterParent;
            var grid = new PropertyGrid { Dock = DockStyle.Fill, SelectedObject = value, HelpVisible = true };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
            var save = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true };
            buttons.Controls.AddRange([save, new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true }]);
            Controls.Add(grid);
            Controls.Add(buttons);
            AcceptButton = save;
            CancelButton = buttons.Controls[1] as Button;
        }
    }

    private sealed class KeyEditorForm : Form
    {
        private readonly TextBox _name = new() { Dock = DockStyle.Fill };
        private readonly TextBox _secret = new() { Dock = DockStyle.Fill, UseSystemPasswordChar = true };
        private readonly bool _requireValue;
        public string KeyName => _name.Text.Trim();
        public string Secret => _secret.Text;

        public KeyEditorForm(string providerName, string existingName, bool requireValue)
        {
            _requireValue = requireValue;
            Text = requireValue ? $"Add key - {providerName}" : $"Edit key - {providerName}";
            Width = 560;
            Height = 220;
            StartPosition = FormStartPosition.CenterParent;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Padding = new Padding(12) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.Controls.Add(new Label { Text = "Key name", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
            layout.Controls.Add(_name, 1, 0);
            layout.Controls.Add(new Label { Text = requireValue ? "Secret value" : "Replacement secret (optional)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
            layout.Controls.Add(_secret, 1, 1);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
            var ok = new Button { Text = "Save", AutoSize = true };
            ok.Click += (_, _) =>
            {
                if (string.IsNullOrWhiteSpace(KeyName) || _requireValue && string.IsNullOrEmpty(Secret))
                {
                    MessageBox.Show(this, "A key name and secret value are required.", "Invalid key", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                DialogResult = DialogResult.OK;
                Close();
            };
            buttons.Controls.AddRange([ok, new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true }]);
            layout.Controls.Add(buttons, 1, 2);
            Controls.Add(layout);
            _name.Text = existingName;
            AcceptButton = ok;
            CancelButton = buttons.Controls[1] as Button;
        }
    }
}
