// Copyright © 2026 Knowledge And Technology Joyfully Engaged (Katje).
namespace KatjeCompiler.Browser;

public static class BrowserWorkspace
{
    public static async Task OpenDefaultBrowserAsync(Form owner, BrowserSessionService service,
        Action<Exception, string>? exceptionReporter = null,
        Func<BrowserPrivacyReportInput, CancellationToken, Task<string>>? analysisCallback = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(service);
        await service.InitializeAsync(cancellationToken);
        IReadOnlyList<BrowserSessionSummary> sessions = await service.GetSessionsAsync(cancellationToken);
        BrowserSessionSummary? session = sessions.FirstOrDefault(item =>
            string.Equals(item.Name, "Default", StringComparison.OrdinalIgnoreCase));
        session ??= await service.CreateSessionAsync("Default", BrowserSession.DefaultHomeUrl, cancellationToken);
        if (session.HomeUrl.Equals("https://www.example.com/", StringComparison.OrdinalIgnoreCase))
            await service.UpdateSessionAsync(session.Id, session.Name, BrowserSession.DefaultHomeUrl, cancellationToken);
        OpenBrowser(owner, service, session.Id, null, exceptionReporter, analysisCallback);
    }

    public static void OpenSessions(Form owner, BrowserSessionService service,
        Action<Exception, string>? exceptionReporter = null,
        Func<BrowserPrivacyReportInput, CancellationToken, Task<string>>? analysisCallback = null)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(service);
        OpenSingleton(owner, static instance => instance is BrowserSessionsDocumentForm,
            () => new BrowserSessionsDocumentForm(service, exceptionReporter ?? ShowException, analysisCallback));
    }

    public static void OpenFavorites(Form owner, BrowserSessionService service,
        Action<Exception, string>? exceptionReporter = null,
        Func<BrowserPrivacyReportInput, CancellationToken, Task<string>>? analysisCallback = null)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(service);
        OpenSingleton(owner, static instance => instance is BrowserFavoritesDocumentForm,
            () => new BrowserFavoritesDocumentForm(service, exceptionReporter ?? ShowException, analysisCallback));
    }

    public static void OpenBrowser(Form owner, BrowserSessionService service, string sessionId, string? url = null,
        Action<Exception, string>? exceptionReporter = null,
        Func<BrowserPrivacyReportInput, CancellationToken, Task<string>>? analysisCallback = null,
        Action<ToolStrip, BrowserDocumentForm>? toolbarCustomizer = null)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(service);
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        Form mdiOwner = GetMdiOwner(owner);
        BrowserDocumentForm? existing = mdiOwner.MdiChildren.OfType<BrowserDocumentForm>()
            .FirstOrDefault(form => string.Equals(form.SessionId, sessionId, StringComparison.Ordinal));
        if (existing is not null)
        {
            if (existing.WindowState == FormWindowState.Minimized)
                existing.WindowState = FormWindowState.Normal;
            if (!string.IsNullOrWhiteSpace(url))
                existing.NavigateTo(url);
            existing.Activate();
            return;
        }
        var document = new BrowserDocumentForm(service, sessionId, url, exceptionReporter ?? ShowException, analysisCallback, toolbarCustomizer)
        {
            MdiParent = mdiOwner
        };
        document.Show();
        document.Activate();
    }

    public static async Task RunAsync(Form owner, string action, Func<Task> operation)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentNullException.ThrowIfNull(operation);
        try
        {
            await operation();
        }
        catch (Exception exception)
        {
            ShowException(owner, exception, action);
        }
    }

    public static Func<BrowserPrivacyReportInput, CancellationToken, Task<string>> CreatePrivacyAnalysisCallback(
        IAiProviderSettingsStore settingsStore, AiModelCatalogService modelCatalog, AiTaskQueueService? taskQueue = null)
    {
        ArgumentNullException.ThrowIfNull(settingsStore);
        ArgumentNullException.ThrowIfNull(modelCatalog);
        return (input, cancellationToken) => taskQueue is null
            ? GeneratePrivacyReportAsync(input, settingsStore, modelCatalog, cancellationToken)
            : taskQueue.Enqueue($"Browser privacy analysis: {input.SessionName}",
                context => GeneratePrivacyReportAsync(input, settingsStore, modelCatalog, context.CancellationToken), cancellationToken);
    }

    public static Func<IReadOnlyList<BrowserFolderFavoriteSummary>, CancellationToken, Task<IReadOnlyList<BrowserFolderFavoritePagePlan>>>
        CreateFolderFavoriteAnalysisCallback(IAiProviderSettingsStore settingsStore, AiModelCatalogService modelCatalog, AiTaskQueueService? taskQueue = null)
    {
        ArgumentNullException.ThrowIfNull(settingsStore);
        ArgumentNullException.ThrowIfNull(modelCatalog);
        return (favorites, cancellationToken) => taskQueue is null
            ? GenerateFolderFavoritePlanAsync(favorites, settingsStore, modelCatalog, cancellationToken)
            : taskQueue.Enqueue($"Organize {favorites.Count:N0} folder favorites",
                context => GenerateFolderFavoritePlanAsync(favorites, settingsStore, modelCatalog, context.CancellationToken), cancellationToken);
    }

    private static async Task<IReadOnlyList<BrowserFolderFavoritePagePlan>> GenerateFolderFavoritePlanAsync(
        IReadOnlyList<BrowserFolderFavoriteSummary> favorites, IAiProviderSettingsStore settingsStore,
        AiModelCatalogService modelCatalog, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(favorites);
        if (favorites.Count == 0) return [];
        if (favorites.Any(item => item.PageId is not null))
            throw new ArgumentException("Only favorites without a page can be analyzed.", nameof(favorites));

        IAiProviderSettings settings = settingsStore.Load();
        string? providerId = settings.DefaultProviders?.GetValueOrDefault(AiModelCapability.TextGeneration.ToString());
        if (string.IsNullOrWhiteSpace(providerId) || !AiModelGroups.TryResolveRuntimeProvider(providerId, out AiProviderKey provider))
            throw new InvalidOperationException("Select a default text-generation provider in AI Providers & Models before organizing folder favorites.");

        string modelId = settings.DefaultTextModels?.GetValueOrDefault(providerId)
            ?? settings.DefaultTextModels?.GetValueOrDefault(provider.ToString())
            ?? await modelCatalog.ResolveModelAsync(provider, AiModelCapability.TextGeneration, cancellationToken);
        var candidates = favorites.Select(item => new
        {
            item.Id,
            item.Name,
            FolderName = Path.GetFileName(Path.TrimEndingDirectorySeparator(item.Path))
        }).ToArray();
        string prompt = $"""
            Organize the following unpaged folder favorites into a small set of pages based on the major subject matter inferred from each favorite's name and folder name.
            Do not include or infer folder paths. Do not rename favorites, invent IDs, omit IDs, or assign an ID more than once.
            Return only a JSON array of objects with a string name and a numeric favoriteIds array. Every input ID must occur exactly once; every page must contain at least one ID.

            Favorites:
            {JsonSerializer.Serialize(candidates)}
            """;
        const string systemInstructions = "You organize folder shortcuts. Return valid JSON only, using only the supplied IDs. Do not provide private reasoning.";
        string response = await AiProviderRegistry.Get(provider).GenerateResponseAsync(settings, modelId, systemInstructions,
            prompt, cancellationToken: cancellationToken).ConfigureAwait(false);
        BrowserFolderFavoritePagePlan[] plan;
        try
        {
            plan = JsonSerializer.Deserialize<BrowserFolderFavoritePagePlan[]>(response,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? throw new JsonException("The AI returned an empty organization plan.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The AI response was not a valid folder-favorites organization plan.", exception);
        }

        HashSet<long> expectedIds = favorites.Select(item => item.Id).ToHashSet();
        HashSet<long> assignedIds = [];
        HashSet<string> pageNames = new(StringComparer.OrdinalIgnoreCase);
        foreach (BrowserFolderFavoritePagePlan group in plan)
        {
            if (group is null || group.FavoriteIds is null || string.IsNullOrWhiteSpace(group.Name) || group.Name.Trim().Length > 128 || !pageNames.Add(group.Name.Trim()) || group.FavoriteIds.Count == 0)
                throw new InvalidDataException("The AI response contains an invalid or duplicate page name, or an empty page.");
            foreach (long id in group.FavoriteIds)
                if (!expectedIds.Contains(id) || !assignedIds.Add(id))
                    throw new InvalidDataException("The AI response contains an unknown or duplicate favorite ID.");
        }
        if (!expectedIds.SetEquals(assignedIds))
            throw new InvalidDataException("The AI response did not organize every unpaged favorite exactly once.");
        return plan;
    }

    private static async Task<string> GeneratePrivacyReportAsync(BrowserPrivacyReportInput input,
        IAiProviderSettingsStore settingsStore, AiModelCatalogService modelCatalog, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        IAiProviderSettings settings = settingsStore.Load();
        string? providerId = settings.DefaultProviders?.GetValueOrDefault(AiModelCapability.TextGeneration.ToString());
        if (string.IsNullOrWhiteSpace(providerId) || !AiModelGroups.TryResolveRuntimeProvider(providerId, out AiProviderKey provider))
            throw new InvalidOperationException("Select a default text-generation provider in AI Providers & Models before requesting a browser privacy analysis.");

        string modelId = settings.DefaultTextModels?.GetValueOrDefault(providerId)
            ?? settings.DefaultTextModels?.GetValueOrDefault(provider.ToString())
            ?? await modelCatalog.ResolveModelAsync(provider, AiModelCapability.TextGeneration, cancellationToken);
        string prompt = $"""
            Create a human-readable Markdown browser privacy report for session '{input.SessionName}'.
            Analyze the most recent browsing history, requested domains, heuristic trackers, cookie metadata, and authentication-header presence.
            Explain what each observed domain may belong to and what each tracker or cookie may be used for, distinguishing verified evidence from inference.
            Identify privacy risks, practical mitigations, and a cautious GDPR/AVG discussion. Do not claim legal compliance or provide legal advice; state what cannot be determined from this telemetry.
            Do not reproduce any authentication or cookie values. No values are included in this data. Do not invent company identities, tracker purposes, or consent status; mark unknowns clearly.
            Use concise headings, a risk summary, evidence-based findings, and actionable recommendations. Do not include private reasoning.

            Observed telemetry (JSON):
            {JsonSerializer.Serialize(input, new JsonSerializerOptions { WriteIndented = true })}
            """;
        const string systemInstructions = "You are a privacy analyst. Produce only an evidence-based Markdown report. Clearly label heuristics and uncertainty, avoid unsupported claims about companies or legal compliance, and never request secrets or include chain-of-thought.";
        return await AiProviderRegistry.Get(provider).GenerateResponseAsync(settings, modelId, systemInstructions,
            prompt, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    private static void OpenSingleton(Form owner, Func<Form, bool> predicate, Func<Form> create)
    {
        Form mdiOwner = GetMdiOwner(owner);
        Form? existing = mdiOwner.MdiChildren.FirstOrDefault(predicate);
        if (existing is not null)
        {
            if (existing.WindowState == FormWindowState.Minimized)
                existing.WindowState = FormWindowState.Normal;
            existing.Activate();
            return;
        }
        Form document = create();
        document.MdiParent = mdiOwner;
        document.Show();
        document.Activate();
    }

    private static void ShowException(Exception exception, string action) =>
        ShowException(Form.ActiveForm ?? throw new InvalidOperationException("No active form is available to display the browser error."), exception, action);

    private static void ShowException(Form owner, Exception exception, string action)
    {
        Log.Error(exception, "Browser action {Action} failed", action);
        if (owner.IsDisposed || owner.Disposing)
            return;
        SharedExceptionDocuments.Show(owner, action, exception);
    }

    private static Form GetMdiOwner(Form owner) => owner.IsMdiContainer ? owner :
        owner.MdiParent ?? throw new InvalidOperationException("The browser document must be opened from an MDI workspace.");
}
