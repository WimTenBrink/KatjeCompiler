namespace KatjeCompiler.Services;

using KatjeCompiler.AI;
using KatjeCompiler.AI.Services.Providers;

internal sealed class BrowserAiAnalysisService(AiProviderVaultService vault, AiModelCatalogService catalog, AiTaskQueueService tasks)
{
    public Func<BrowserPrivacyReportInput, CancellationToken, Task<string>> CreatePrivacyAnalysisCallback() =>
        (input, cancellationToken) => tasks.Enqueue($"Browser privacy analysis: {input.SessionName}",
            context => GeneratePrivacyReportAsync(input, context.CancellationToken), cancellationToken);

    public Func<IReadOnlyList<BrowserFolderFavoriteSummary>, CancellationToken, Task<IReadOnlyList<BrowserFolderFavoritePagePlan>>>
        CreateFolderFavoriteAnalysisCallback() => (favorites, cancellationToken) =>
        tasks.Enqueue($"Organize {favorites.Count:N0} folder favorites",
            context => OrganizeFolderFavoritesAsync(favorites, context.CancellationToken), cancellationToken);

    private async Task<string> GeneratePrivacyReportAsync(BrowserPrivacyReportInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        (IAiProviderSettings settings, AiProviderKey provider, string modelId) = await ResolveTextModelAsync(cancellationToken).ConfigureAwait(false);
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

    private async Task<IReadOnlyList<BrowserFolderFavoritePagePlan>> OrganizeFolderFavoritesAsync(
        IReadOnlyList<BrowserFolderFavoriteSummary> favorites, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(favorites);
        if (favorites.Count == 0) return [];
        if (favorites.Any(item => item.PageId is not null))
            throw new ArgumentException("Only favorites without a page can be analyzed.", nameof(favorites));

        (IAiProviderSettings settings, AiProviderKey provider, string modelId) = await ResolveTextModelAsync(cancellationToken).ConfigureAwait(false);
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
            if (group is null || group.FavoriteIds is null || string.IsNullOrWhiteSpace(group.Name) ||
                group.Name.Trim().Length > 128 || !pageNames.Add(group.Name.Trim()) || group.FavoriteIds.Count == 0)
                throw new InvalidDataException("The AI response contains an invalid or duplicate page name, or an empty page.");
            foreach (long id in group.FavoriteIds)
                if (!expectedIds.Contains(id) || !assignedIds.Add(id))
                    throw new InvalidDataException("The AI response contains an unknown or duplicate favorite ID.");
        }
        if (!expectedIds.SetEquals(assignedIds))
            throw new InvalidDataException("The AI response did not organize every unpaged favorite exactly once.");
        return plan;
    }

    private async Task<(IAiProviderSettings Settings, AiProviderKey Provider, string ModelId)> ResolveTextModelAsync(
        CancellationToken cancellationToken)
    {
        IAiProviderSettings settings = vault.Load();
        string? providerId = settings.DefaultProviders.GetValueOrDefault(AiModelCapability.TextGeneration.ToString());
        if (string.IsNullOrWhiteSpace(providerId) || !AiModelGroups.TryResolveRuntimeProvider(providerId, out AiProviderKey provider))
            throw new InvalidOperationException("Select a default text-generation provider in AI Providers & Models first.");
        string modelId = settings.DefaultTextModels.GetValueOrDefault(providerId)
            ?? settings.DefaultTextModels.GetValueOrDefault(provider.ToString())
            ?? await catalog.ResolveModelAsync(provider, AiModelCapability.TextGeneration, cancellationToken).ConfigureAwait(false);
        return (settings, provider, modelId);
    }
}
