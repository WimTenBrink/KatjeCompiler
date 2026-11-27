namespace KatjeCompiler.AI.Services;

public sealed class AiModelCatalogService(HttpClient httpClient, IAiProviderSettingsStore vault) : IDisposable
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private AiProviderCatalog? _cachedCatalog;
    private string? _cachedCredentialFingerprint;
    private DateTimeOffset _cacheExpiresUtc;

    public async Task<AiProviderCatalog> GetCatalogAsync(bool forceRefresh = false,
        CancellationToken cancellationToken = default)
    {
        AppCredentials credentials = vault.Load();
        AiProviderVaultDocument imported = new AiProviderVaultService().LoadDocument();
        ApplySharedSettings(credentials, imported);
        string credentialFingerprint = GetCredentialFingerprint(credentials) + GetVaultCatalogFingerprint(imported);
        if (!forceRefresh && _cachedCatalog is not null && DateTimeOffset.UtcNow < _cacheExpiresUtc &&
            string.Equals(_cachedCredentialFingerprint, credentialFingerprint, StringComparison.Ordinal))
            return _cachedCatalog;

        await _refreshLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!forceRefresh && _cachedCatalog is not null && DateTimeOffset.UtcNow < _cacheExpiresUtc &&
                string.Equals(_cachedCredentialFingerprint, credentialFingerprint, StringComparison.Ordinal))
                return _cachedCatalog;


            AiProviderCatalogEntry[] results = await Task.WhenAll(AiProviderRegistry.All.Select(provider =>
                provider.GetModelsAsync(httpClient, credentials, cancellationToken))).ConfigureAwait(false);
            var savedModels = imported.Models
                .Where(model => AiModelGroups.TryResolveRuntimeProvider(model.ProviderId, out _))
                .Select(model => new AiProviderModel(ResolveRuntimeProvider(model.ProviderId), model.Id,
                    string.IsNullOrWhiteSpace(model.DisplayName) ? model.Id : model.DisplayName, model.Details, model.Capabilities,
                    model.ProviderCreatedUtc?.ToUnixTimeSeconds()))
                .GroupBy(model => model.Provider);
            var modelsByProvider = savedModels.ToDictionary(group => group.Key, group => group.ToArray());
            results = results.Select(entry => modelsByProvider.TryGetValue(entry.Provider, out AiProviderModel[]? saved)
                ? entry with { Models = entry.Models.Concat(saved).DistinctBy(model => model.Id, StringComparer.OrdinalIgnoreCase).ToArray() }
                : entry).ToArray();
            _cachedCatalog = new AiProviderCatalog(results);
            _cachedCredentialFingerprint = credentialFingerprint;
            _cacheExpiresUtc = DateTimeOffset.UtcNow.Add(CacheDuration);
            return _cachedCatalog;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private static AiProviderKey ResolveRuntimeProvider(string providerId)
    {
        if (AiModelGroups.TryResolveRuntimeProvider(providerId, out AiProviderKey provider)) return provider;
        throw new ArgumentOutOfRangeException(nameof(providerId), providerId, "No runtime provider is registered for this inventory entry.");
    }

    private static void ApplySharedSettings(AppCredentials settings, AiProviderVaultDocument document)
    {
        settings.ProviderApiKeys ??= new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        settings.SelectedProviderApiKeys ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (IGrouping<string, AiProviderVaultKey> providerKeys in document.Keys.GroupBy(key => key.ProviderId, StringComparer.OrdinalIgnoreCase))
        {
            settings.ProviderApiKeys[providerKeys.Key] = providerKeys.ToDictionary(key => key.Name, key => key.Value, StringComparer.OrdinalIgnoreCase);
            if (document.SelectedKeys.TryGetValue(providerKeys.Key, out string? selected))
                settings.SelectedProviderApiKeys[providerKeys.Key] = selected;
        }
        foreach ((string provider, string model) in document.DefaultTextModels)
            if (!settings.DefaultTextModels.ContainsKey(provider)) settings.DefaultTextModels[provider] = model;
        foreach ((string provider, string model) in document.DefaultVisionModels)
            if (!settings.DefaultVisionModels.ContainsKey(provider)) settings.DefaultVisionModels[provider] = model;
        foreach ((string provider, string model) in document.DefaultImageModels)
            if (!settings.DefaultImageModels.ContainsKey(provider)) settings.DefaultImageModels[provider] = model;
    }

    private static string GetVaultCatalogFingerprint(AiProviderVaultDocument document)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            document.Providers,
            document.Models,
            document.SelectedKeys,
            document.DefaultTextModels,
            document.DefaultVisionModels,
            document.DefaultImageModels,
            document.TaskDefaults
        });
        try { return Convert.ToHexString(SHA256.HashData(bytes)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public async Task<int> RefreshProviderModelsAsync(string providerId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        if (!AiModelGroups.TryResolveRuntimeProvider(providerId, out AiProviderKey provider))
            throw new NotSupportedException($"No model-list API is registered for provider '{providerId}'.");

        AppCredentials credentials = vault.Load();
        AiProviderVaultDocument imported = new AiProviderVaultService().LoadDocument();
        ApplySharedSettings(credentials, imported);
        AiProviderCatalogEntry result = await AiProviderRegistry.Get(provider)
            .GetModelsAsync(httpClient, credentials, cancellationToken).ConfigureAwait(false);
        if (result.Error is not null)
            throw new InvalidOperationException($"Unable to retrieve models from {providerId}: {result.Error}");

        AiProviderVaultService sharedVault = new();
        AiProviderVaultDocument document = sharedVault.LoadDocument();
        string canonicalProviderId = providerId.Equals("ChatGPT", StringComparison.OrdinalIgnoreCase) ? "OpenAI" :
            providerId.Equals("Imagen", StringComparison.OrdinalIgnoreCase) ? "Gemini" : providerId;
        if (!document.Providers.Any(item => string.Equals(item.Id, canonicalProviderId, StringComparison.OrdinalIgnoreCase)))
            document.Providers.Add(new AiProviderVaultProvider { Id = canonicalProviderId, Name = canonicalProviderId });
        foreach (AiProviderModel model in result.Models)
        {
            AiProviderVaultModel? existing = document.Models.FirstOrDefault(item =>
                string.Equals(item.ProviderId, canonicalProviderId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(item.Id, model.Id, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
                document.Models.Add(new AiProviderVaultModel
                {
                    ProviderId = canonicalProviderId,
                    Id = model.Id,
                    DisplayName = model.DisplayName,
                    Details = model.Details,
                    Capabilities = model.Capabilities,
                    ProviderCreatedUtc = model.CreatedUtc is long created ? DateTimeOffset.FromUnixTimeSeconds(created) : null
                });
            else
            {
                existing.DisplayName = model.DisplayName;
                existing.Details = model.Details;
                existing.Capabilities = model.Capabilities;
                if (model.CreatedUtc is long created) existing.ProviderCreatedUtc = DateTimeOffset.FromUnixTimeSeconds(created);
            }
        }
        sharedVault.SaveDocument(document);
        return result.Models.Count;
    }

    public async Task<string> ResolveModelAsync(AiProviderKey provider, AiModelCapability capability,
        CancellationToken cancellationToken = default)
    {
        AiProviderCatalog catalog = await GetCatalogAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        AiProviderCatalogEntry entry = catalog.Providers.First(item => item.Provider == provider);
        if (entry.Error is not null)
            throw new InvalidOperationException($"Unable to load {provider} models: {entry.Error}");

        AiProviderModel[] supported = entry.Models
            .Where(model => model.Capabilities.HasFlag(capability))
            .ToArray();
        if (supported.Length == 0)
            throw new InvalidOperationException($"{provider} returned no currently available models supporting {capability}. Open Documents > AI Providers & Models to review the provider response.");

        AppCredentials credentials = vault.Load();
        Dictionary<string, string> defaults = capability switch
        {
            AiModelCapability.ImageGeneration => credentials.DefaultImageModels ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            AiModelCapability.ImageInput => credentials.DefaultVisionModels ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            _ => credentials.DefaultTextModels ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        };
        string? selected = defaults.GetValueOrDefault(provider.ToString());
        AiProviderModel? selectedModel = selected is null
            ? null
            : supported.FirstOrDefault(model => string.Equals(model.Id, selected, StringComparison.Ordinal));
        if (selectedModel is not null) return selectedModel.Id;

        AiProviderModel fallback = supported[0];
        if (!string.IsNullOrWhiteSpace(selected))
            Log.Warning("Saved {Provider} {Capability} model {ModelId} is no longer available; using {FallbackModelId} for this request",
                provider, capability, selected, fallback.Id);
        return fallback.Id;
    }

    private async Task<AiProviderCatalogEntry> FetchOpenAiAsync(string apiKey, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            return Unconfigured(AiProviderKey.OpenAI);
        try
        {
            using JsonDocument document = await GetJsonAsync(AiProviderKey.OpenAI,
                AiProviderRegistry.Get(AiProviderKey.OpenAI).ModelsEndpoint, apiKey, cancellationToken).ConfigureAwait(false);
            var models = new List<AiProviderModel>();
            if (document.RootElement.TryGetProperty("data", out JsonElement data) && data.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in data.EnumerateArray())
                {
                    string? id = GetString(item, "id");
                    if (string.IsNullOrWhiteSpace(id) || IsInactive(item)) continue;
                    AiModelCapability capability = ClassifyOpenAiModel(id);
                    long? created = GetInt64(item, "created");
                    string details = BuildDetails(item, ("owned_by", "Owner"), ("created", "Created (Unix)"),
                        ("shutdown_date", "Shutdown date"));
                    if (capability != AiModelCapability.None)
                        details += " | Purpose is inferred from this API-listed model ID; OpenAI does not return modalities or a model description from the list endpoint.";
                    else
                        details += " | OpenAI does not report this model's supported purpose in the list response.";
                    models.Add(new AiProviderModel(AiProviderKey.OpenAI, id, id, details, capability, created));
                }
            }
            return Success(AiProviderKey.OpenAI, models.OrderByDescending(model => model.CreatedUtc)
                .ThenBy(model => model.Id, StringComparer.OrdinalIgnoreCase));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            return Failed(AiProviderKey.OpenAI, exception);
        }
    }

    private async Task<AiProviderCatalogEntry> FetchGeminiAsync(string apiKey, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            return Unconfigured(AiProviderKey.Gemini);
        try
        {
            var models = new List<AiProviderModel>();
            string? pageToken = null;
            do
            {
                string url = $"{AiProviderRegistry.Get(AiProviderKey.Gemini).ModelsEndpoint}?pageSize=1000" +
                    (string.IsNullOrWhiteSpace(pageToken) ? string.Empty : $"&pageToken={Uri.EscapeDataString(pageToken)}");
                using JsonDocument document = await GetJsonAsync(AiProviderKey.Gemini, url, apiKey, cancellationToken)
                    .ConfigureAwait(false);
                if (document.RootElement.TryGetProperty("models", out JsonElement data) && data.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement item in data.EnumerateArray())
                    {
                        string? rawName = GetString(item, "name");
                        if (string.IsNullOrWhiteSpace(rawName) || IsInactive(item)) continue;
                        string id = rawName.StartsWith("models/", StringComparison.Ordinal) ? rawName[7..] : rawName;
                        string[] methods = GetStringArray(item, "supportedGenerationMethods");
                        AiModelCapability capability = ClassifyGeminiModel(item, methods);
                        string displayName = GetString(item, "displayName") ?? id;
                        string details = BuildGeminiDetails(item, methods);
                        if (capability.HasFlag(AiModelCapability.ImageInput) &&
                            !GetStringArray(item, "inputModalities").Contains("IMAGE", StringComparer.OrdinalIgnoreCase))
                            details += " | Image input inferred from the Gemini model family; the list response omitted input modalities.";
                        if (capability.HasFlag(AiModelCapability.ImageGeneration) &&
                            !GetStringArray(item, "outputModalities").Contains("IMAGE", StringComparer.OrdinalIgnoreCase))
                            details += " | Image generation inferred from the model ID; the list response omitted output modalities.";
                        models.Add(new AiProviderModel(AiProviderKey.Gemini, id, displayName, details, capability,
                            GetInt64(item, "created")));
                    }
                }
                string? nextPageToken = GetString(document.RootElement, "nextPageToken");
                if (string.IsNullOrWhiteSpace(nextPageToken) || string.Equals(nextPageToken, pageToken, StringComparison.Ordinal)) break;
                pageToken = nextPageToken;
            } while (true);
            return Success(AiProviderKey.Gemini, OrderModelsNewestFirst(models));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            return Failed(AiProviderKey.Gemini, exception);
        }
    }

    private async Task<AiProviderCatalogEntry> FetchGroqAsync(string apiKey, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            return Unconfigured(AiProviderKey.Groq);
        try
        {
            using JsonDocument document = await GetJsonAsync(AiProviderKey.Groq,
                AiProviderRegistry.Get(AiProviderKey.Groq).ModelsEndpoint, apiKey, cancellationToken).ConfigureAwait(false);
            var models = new List<AiProviderModel>();
            if (document.RootElement.TryGetProperty("data", out JsonElement data) && data.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in data.EnumerateArray())
                {
                    string? id = GetString(item, "id");
                    if (string.IsNullOrWhiteSpace(id) || IsInactive(item)) continue;
                    AiModelCapability capability = ClassifyGroqModel(item);
                    string details = BuildDetails(item, ("owned_by", "Owner"), ("context_window", "Context window"),
                        ("max_completion_tokens", "Max completion tokens"), ("active", "Active"),
                        ("deprecation_date", "Deprecation date"));
                    details += BuildGroqArchitectureDetails(item);
                    if (capability == AiModelCapability.None)
                        details += " | The model-list response did not report a supported purpose.";
                    else if (!TryGetProperty(item, "capabilities", out _) && !TryGetProperty(item, "architecture", out _) &&
                        capability.HasFlag(AiModelCapability.TextGeneration))
                        details += " | Chat support is inferred from the model ID because Groq's model-list response did not include capability metadata.";
                    if (details.StartsWith("No additional model details", StringComparison.Ordinal))
                        details = "Groq's active-model list does not provide a model description.";
                    models.Add(new AiProviderModel(AiProviderKey.Groq, id, id, details, capability, GetInt64(item, "created")));
                }
            }
            return Success(AiProviderKey.Groq, OrderModelsNewestFirst(models));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            return Failed(AiProviderKey.Groq, exception);
        }
    }

    private async Task<AiProviderCatalogEntry> FetchCompatibleAsync(AiProviderKey provider,
        IAiProviderDefinition definition, AppCredentials credentials, CancellationToken cancellationToken)
    {
        string apiKey = AiProviderKeyStore.GetApiKey(credentials, definition.CredentialProviderName);
        if (string.IsNullOrWhiteSpace(apiKey) && !definition.IsAnonymousLocalProvider) return Unconfigured(provider);
        try
        {
            using JsonDocument document = await GetJsonAsync(provider, definition.ModelsEndpoint, apiKey, cancellationToken)
                .ConfigureAwait(false);
            JsonElement modelsElement = TryGetProperty(document.RootElement, "data", out JsonElement data)
                ? data
                : TryGetProperty(document.RootElement, "models", out JsonElement models) ? models : default;
            var modelsFound = new List<AiProviderModel>();
            if (modelsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in modelsElement.EnumerateArray())
                {
                    string? id = GetString(item, "id") ?? GetString(item, "name");
                    if (string.IsNullOrWhiteSpace(id) || IsInactive(item)) continue;
                    AiModelCapability capabilities = ClassifyCompatibleModel(id, provider);
                    string details = BuildDetails(item, ("description", "Description"), ("context_length", "Context length"),
                        ("context_window", "Context window"), ("owned_by", "Owner"), ("created", "Created (Unix)"));
                    if (TryGetProperty(item, "architecture", out JsonElement architecture))
                    {
                        string[] inputModalities = GetStringArray(architecture, "input_modalities");
                        string inputs = string.Join(", ", inputModalities);
                        if (!string.IsNullOrWhiteSpace(inputs)) AddDetailTo(ref details, "Input modalities", inputs);
                        if (inputModalities.Contains("image", StringComparer.OrdinalIgnoreCase))
                            capabilities |= AiModelCapability.ImageInput;
                    }
                    if (capabilities == AiModelCapability.None)
                        details += " | Model purpose could not be inferred from its ID or list metadata.";
                    modelsFound.Add(new AiProviderModel(provider, id, id, details, capabilities, GetInt64(item, "created")));
                }
            }
            return Success(provider, OrderModelsNewestFirst(modelsFound));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            return Failed(provider, exception);
        }
    }

    private async Task<JsonDocument> GetJsonAsync(AiProviderKey provider, string url, string? apiKey,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            if (provider == AiProviderKey.Gemini)
                request.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);
            else
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }
        using HttpResponseMessage response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            string reason = TryReadErrorMessage(body) ?? "The provider did not return error details.";
            throw new HttpRequestException($"Provider returned HTTP {(int)response.StatusCode}: {reason}", null, response.StatusCode);
        }
        try
        {
            return JsonDocument.Parse(body);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"{provider} returned malformed model-list JSON.", exception);
        }
    }

    private static string GetCredentialFingerprint(AppCredentials credentials)
    {
        var values = new List<string>
        {
            credentials.OpenAiApiKey,
            credentials.GeminiApiKey,
            credentials.GroqApiKey
        };
        if (credentials.SelectedProviderApiKeys is not null)
        {
            foreach ((string provider, string selectedName) in credentials.SelectedProviderApiKeys.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
            {
                values.Add(provider);
                values.Add(selectedName);
            }
        }
        if (credentials.ProviderApiKeys is not null)
        {
            foreach ((string provider, Dictionary<string, string> keys) in credentials.ProviderApiKeys.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
            {
                values.Add(provider);
                foreach ((string name, string key) in keys.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
                {
                    values.Add(name);
                    values.Add(key);
                }
            }
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\0", values))));
    }

    private static AiModelCapability ClassifyCompatibleModel(string id, AiProviderKey provider)
    {
        string normalized = id.ToLowerInvariant();
        if (normalized.Contains("embed", StringComparison.Ordinal) || normalized.Contains("rerank", StringComparison.Ordinal) ||
            normalized.Contains("whisper", StringComparison.Ordinal) || normalized.Contains("tts", StringComparison.Ordinal) ||
            normalized.Contains("speech", StringComparison.Ordinal) || normalized.Contains("audio", StringComparison.Ordinal) ||
            normalized.Contains("guard", StringComparison.Ordinal) || normalized.Contains("moderation", StringComparison.Ordinal))
            return AiModelCapability.None;

        AiModelCapability result = AiModelCapability.TextGeneration;
        if (normalized.Contains("vision", StringComparison.Ordinal) || normalized.Contains("-vl", StringComparison.Ordinal) ||
            normalized.Contains("pixtral", StringComparison.Ordinal) || normalized.Contains("llava", StringComparison.Ordinal) ||
            normalized.Contains("multimodal", StringComparison.Ordinal) || normalized.Contains("4o", StringComparison.Ordinal) ||
            provider == AiProviderKey.Ollama && (normalized.Contains("llama3.2-vision", StringComparison.Ordinal) ||
                normalized.Contains("qwen2.5vl", StringComparison.Ordinal) || normalized.Contains("qwen3-vl", StringComparison.Ordinal)))
            result |= AiModelCapability.ImageInput;
        return result;
    }

    private static void AddDetailTo(ref string details, string label, string value)
    {
        if (details.StartsWith("No additional model details", StringComparison.Ordinal)) details = string.Empty;
        details = string.IsNullOrWhiteSpace(details) ? $"{label}: {value}" : $"{details} | {label}: {value}";
    }

    private static AiModelCapability ClassifyOpenAiModel(string id)
    {
        string normalized = id.ToLowerInvariant();
        if (normalized.StartsWith("gpt-image-", StringComparison.Ordinal) ||
            normalized.StartsWith("chatgpt-image-", StringComparison.Ordinal) ||
            normalized.StartsWith("dall-e-", StringComparison.Ordinal))
            return AiModelCapability.ImageGeneration;
        bool supportsResponsesApi = normalized.StartsWith("gpt-", StringComparison.Ordinal) ||
            normalized.StartsWith("chatgpt-", StringComparison.Ordinal) ||
            normalized.StartsWith("o1", StringComparison.Ordinal) ||
            normalized.StartsWith("o3", StringComparison.Ordinal) ||
            normalized.StartsWith("o4", StringComparison.Ordinal);
        if (!supportsResponsesApi || IsNonChatModel(normalized)) return AiModelCapability.None;

        AiModelCapability result = AiModelCapability.TextGeneration;
        if (normalized.StartsWith("gpt-4o", StringComparison.Ordinal) ||
            normalized.StartsWith("gpt-4.1", StringComparison.Ordinal) ||
            normalized.StartsWith("gpt-5", StringComparison.Ordinal) ||
            normalized.StartsWith("gpt-6", StringComparison.Ordinal) ||
            normalized.StartsWith("o1", StringComparison.Ordinal) ||
            normalized.StartsWith("o3", StringComparison.Ordinal) ||
            normalized.StartsWith("o4", StringComparison.Ordinal))
            result |= AiModelCapability.ImageInput;
        return result;
    }

    private static AiModelCapability ClassifyGeminiModel(JsonElement model, IReadOnlyCollection<string> methods)
    {
        string id = GetString(model, "name") ?? string.Empty;
        AiModelCapability result = AiModelCapability.None;
        bool supportsContent = methods.Contains("generateContent", StringComparer.OrdinalIgnoreCase);
        if (supportsContent && !IsGeminiSpecializedModel(id))
            result |= AiModelCapability.TextGeneration;

        string[] input = GetStringArray(model, "inputModalities");
        string[] output = GetStringArray(model, "outputModalities");
        if (input.Contains("IMAGE", StringComparer.OrdinalIgnoreCase) ||
            (supportsContent && IsGeminiImageInputModel(id)))
            result |= AiModelCapability.ImageInput;
        if (output.Contains("IMAGE", StringComparer.OrdinalIgnoreCase) || IsGeminiImageGenerationModel(id))
            result |= AiModelCapability.ImageGeneration;
        return result;
    }

    private static AiModelCapability ClassifyGroqModel(JsonElement model)
    {
        AiModelCapability result = AiModelCapability.None;
        string id = GetString(model, "id") ?? string.Empty;
        if (TryGetProperty(model, "capabilities", out JsonElement capabilities))
        {
            if (GetBoolean(capabilities, "supports_chat_completions") == true ||
                GetBoolean(capabilities, "supports_chat_completion") == true)
                result |= AiModelCapability.TextGeneration;
            if (GetBoolean(capabilities, "supports_vision") == true)
                result |= AiModelCapability.ImageInput;
            if (GetBoolean(capabilities, "supports_image_generation") == true)
                result |= AiModelCapability.ImageGeneration;
        }
        if (TryGetProperty(model, "architecture", out JsonElement architecture))
        {
            string[] input = GetStringArray(architecture, "input_modalities");
            string[] output = GetStringArray(architecture, "output_modalities");
            string? modality = GetString(architecture, "modality");
            if (output.Contains("text", StringComparer.OrdinalIgnoreCase) ||
                string.Equals(modality, "text->text", StringComparison.OrdinalIgnoreCase))
                result |= AiModelCapability.TextGeneration;
            if (input.Contains("image", StringComparer.OrdinalIgnoreCase))
                result |= AiModelCapability.ImageInput;
            if (output.Contains("image", StringComparer.OrdinalIgnoreCase))
                result |= AiModelCapability.ImageGeneration;
        }
        if (!IsGroqNonChatModel(id))
            result |= AiModelCapability.TextGeneration;
        if ((id.Contains("vision", StringComparison.OrdinalIgnoreCase) ||
            id.Contains("llava", StringComparison.OrdinalIgnoreCase)) &&
            !IsGroqNonChatModel(id))
            result |= AiModelCapability.ImageInput;
        return result;
    }

    private static bool IsGeminiSpecializedModel(string id) =>
        ContainsAny(id, "embedding", "native-audio", "-audio", "-tts", "transcrib", "-live", "lyria", "robotics", "aqa", "-image", "imagen", "nano-banana");

    private static bool IsGeminiImageInputModel(string id) =>
        id.Contains("gemini-", StringComparison.OrdinalIgnoreCase) &&
        !ContainsAny(id, "-image", "imagen", "embedding", "audio", "-tts", "transcrib", "-live", "lyria", "robotics");

    private static bool IsGeminiImageGenerationModel(string id) =>
        ContainsAny(id, "imagen", "-image", "nano-banana");

    private static bool IsGroqNonChatModel(string id) =>
        ContainsAny(id, "whisper", "transcrib", "-tts", "speech", "orpheus", "prompt-guard", "safeguard", "embedding");

    private static bool ContainsAny(string value, params string[] terms) =>
        terms.Any(term => value.Contains(term, StringComparison.OrdinalIgnoreCase));

    private static bool IsNonChatModel(string id)
    {
        string normalized = id.ToLowerInvariant();
        return new[] { "embedding", "whisper", "transcribe", "tts", "moderation", "guard", "rerank", "audio", "realtime", "search-preview" }
            .Any(token => normalized.Contains(token, StringComparison.Ordinal));
    }

    private static bool IsInactive(JsonElement model)
    {
        if (GetBoolean(model, "active") == false || GetBoolean(model, "deprecated") == true ||
            GetBoolean(model, "retired") == true) return true;
        string? shutdownDate = GetString(model, "shutdown_date") ?? GetString(model, "deprecation_date");
        if (DateOnly.TryParse(shutdownDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date) &&
            date <= DateOnly.FromDateTime(DateTime.UtcNow)) return true;
        string? status = GetString(model, "status");
        if (status is not null && new[] { "deprecated", "retired", "inactive", "disabled" }
            .Contains(status, StringComparer.OrdinalIgnoreCase)) return true;
        string? description = GetString(model, "description");
        return description is not null && new[] { "deprecated", "retired", "no longer available" }
            .Any(term => description.Contains(term, StringComparison.OrdinalIgnoreCase));
    }

    private static AiProviderCatalogEntry Success(AiProviderKey provider, IEnumerable<AiProviderModel> models) =>
        new(provider, models.ToArray());

    private static IEnumerable<AiProviderModel> OrderModelsNewestFirst(IEnumerable<AiProviderModel> models) =>
        models.OrderByDescending(model => model.CreatedUtc ?? 0)
            .ThenByDescending(model => GetModelVersion(model.Id))
            .ThenBy(model => model.Id, StringComparer.OrdinalIgnoreCase);

    private static decimal GetModelVersion(string id)
    {
        foreach (string segment in id.Split(['/', '-', '_'], StringSplitOptions.RemoveEmptyEntries))
        {
            string numeric = new(segment.TakeWhile(character => char.IsAsciiDigit(character) || character == '.').ToArray());
            if (numeric.Length > 0 && decimal.TryParse(numeric, NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out decimal version))
                return version;
        }
        return 0;
    }

    private static AiProviderCatalogEntry Unconfigured(AiProviderKey provider) =>
        new(provider, [], "API key is not configured in Tools > AI Providers & Models.");

    private static AiProviderCatalogEntry Failed(AiProviderKey provider, Exception exception)
    {
        Log.Warning(exception, "Unable to load available models from {Provider}", provider);
        return new AiProviderCatalogEntry(provider, [], exception.Message);
    }

    private static string BuildGroqArchitectureDetails(JsonElement model)
    {
        if (!TryGetProperty(model, "architecture", out JsonElement architecture)) return string.Empty;
        var details = new List<string>();
        AddDetail(details, "Modality", GetString(architecture, "modality"));
        AddDetail(details, "Input modalities", string.Join(", ", GetStringArray(architecture, "input_modalities")));
        AddDetail(details, "Output modalities", string.Join(", ", GetStringArray(architecture, "output_modalities")));
        return details.Count == 0 ? string.Empty : " | " + string.Join(" | ", details);
    }

    private static string BuildGeminiDetails(JsonElement model, IReadOnlyCollection<string> methods)
    {
        var details = new List<string>();
        AddDetail(details, "Description", GetString(model, "description"));
        AddDetail(details, "Base model", GetString(model, "baseModelId"));
        AddDetail(details, "Version", GetString(model, "version"));
        AddDetail(details, "Input tokens", GetInt64(model, "inputTokenLimit")?.ToString(CultureInfo.InvariantCulture));
        AddDetail(details, "Output tokens", GetInt64(model, "outputTokenLimit")?.ToString(CultureInfo.InvariantCulture));
        AddDetail(details, "Methods", string.Join(", ", methods));
        return details.Count == 0 ? "No additional model details were supplied by Google." : string.Join(" | ", details);
    }

    private static string BuildDetails(JsonElement model, params (string Property, string Label)[] fields)
    {
        var details = new List<string>();
        foreach ((string property, string label) in fields)
        {
            if (!TryGetProperty(model, property, out JsonElement value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
                continue;
            string text = value.ValueKind == JsonValueKind.String ? value.GetString()! : value.ToString();
            AddDetail(details, label, text);
        }
        return details.Count == 0 ? "No additional model details were supplied by the provider." : string.Join(" | ", details);
    }

    private static void AddDetail(List<string> details, string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value)) details.Add($"{label}: {value}");
    }

    private static string? GetString(JsonElement element, string property) =>
        TryGetProperty(element, property, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static long? GetInt64(JsonElement element, string property) =>
        TryGetProperty(element, property, out JsonElement value) && value.TryGetInt64(out long number)
            ? number
            : null;

    private static bool? GetBoolean(JsonElement element, string property) =>
        TryGetProperty(element, property, out JsonElement value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : null;

    private static string[] GetStringArray(JsonElement element, string property) =>
        TryGetProperty(element, property, out JsonElement value) ? GetStringArray(value) : [];

    private static string[] GetStringArray(JsonElement value) => value.ValueKind == JsonValueKind.Array
        ? value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString()!).ToArray()
        : [];

    private static bool TryGetProperty(JsonElement element, string property, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
            return element.TryGetProperty(property, out value);
        value = default;
        return false;
    }

    private static string? TryReadErrorMessage(string body)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("error", out JsonElement error))
            {
                if (error.ValueKind == JsonValueKind.Object && GetString(error, "message") is { } message) return message;
                if (error.ValueKind == JsonValueKind.String) return error.GetString();
            }
            return GetString(document.RootElement, "message");
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public void Dispose()
    {
        _refreshLock.Dispose();
        httpClient.Dispose();
    }
}
