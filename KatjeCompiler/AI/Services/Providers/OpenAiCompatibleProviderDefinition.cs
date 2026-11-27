namespace KatjeCompiler.AI.Services.Providers;

public abstract class OpenAiCompatibleProviderDefinition(
    AiProviderKey key,
    string credentialProviderName,
    string endpoint,
    bool supportsJsonResponseFormat = true,
    bool isAnonymousLocalProvider = false,
    string? modelsEndpoint = null) : IAiProviderDefinition
{
    public AiProviderKey Key { get; } = key;
    public string CredentialProviderName { get; } = credentialProviderName;
    public string DefaultApiEndpoint { get; } = endpoint.TrimEnd('/');
    public string DefaultModelsEndpoint { get; } = modelsEndpoint ?? $"{endpoint.TrimEnd('/')}/models";
    public string ApiEndpoint => AiProviderVaultEndpoints.GetApiEndpoint(Key, DefaultApiEndpoint);
    public string ModelsEndpoint => AiProviderVaultEndpoints.GetModelsEndpoint(Key, DefaultModelsEndpoint);
    public bool IsAnonymousLocalProvider { get; } = isAnonymousLocalProvider;
    public bool SupportsJsonResponseFormat { get; } = supportsJsonResponseFormat;

    public virtual async Task<AiProviderCatalogEntry> GetModelsAsync(HttpClient httpClient,
        AppCredentials credentials, CancellationToken cancellationToken = default)
    {
        string apiKey = AiProviderKeyStore.GetApiKey(credentials, CredentialProviderName);
        if (string.IsNullOrWhiteSpace(apiKey) && !IsAnonymousLocalProvider)
            return new AiProviderCatalogEntry(Key, [], "API key is not configured in Tools > AI Providers & Models.");

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, ModelsEndpoint);
            if (!string.IsNullOrWhiteSpace(apiKey))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            using HttpResponseMessage response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"{Key} returned HTTP {(int)response.StatusCode} while listing models.", null, response.StatusCode);

            using JsonDocument document = JsonDocument.Parse(body);
            JsonElement modelsElement = TryGetArray(document.RootElement, "data", out JsonElement data)
                ? data
                : TryGetArray(document.RootElement, "models", out JsonElement models) ? models : default;
            if (modelsElement.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException($"{Key} returned a model-list response without a data or models array.");
            var results = new List<AiProviderModel>();
            if (modelsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in modelsElement.EnumerateArray())
                {
                    string? id = ReadString(item, "id") ?? ReadString(item, "name");
                    if (string.IsNullOrWhiteSpace(id) || IsInactive(item)) continue;
                    AiModelCapability capabilities = ClassifyCapabilities(item, id);
                    string details = BuildModelDetails(item);
                    results.Add(new AiProviderModel(Key, id, ReadString(item, "display_name") ?? id,
                        details, capabilities, ReadLong(item, "created")));
                }
            }
            return new AiProviderCatalogEntry(Key, OrderModelsNewestFirst(results).ToArray());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            Log.Warning(exception, "Unable to load available models from {Provider}", Key);
            return new AiProviderCatalogEntry(Key, [], exception.Message);
        }
    }

    protected static bool TryGetArray(JsonElement root, string property, out JsonElement value)
    {
        value = default;
        return root.ValueKind == JsonValueKind.Object && root.TryGetProperty(property, out value) && value.ValueKind == JsonValueKind.Array;
    }

    protected static string? ReadString(JsonElement root, string property) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    protected static long? ReadLong(JsonElement root, string property) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(property, out JsonElement value) && value.TryGetInt64(out long number)
            ? number : null;

    private static bool IsInactive(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object) return false;
        if (item.TryGetProperty("active", out JsonElement active) && active.ValueKind == JsonValueKind.False ||
            item.TryGetProperty("deprecated", out JsonElement deprecated) && deprecated.ValueKind == JsonValueKind.True ||
            item.TryGetProperty("retired", out JsonElement retired) && retired.ValueKind == JsonValueKind.True)
            return true;
        string? status = ReadString(item, "status");
        if (status is not null && new[] { "inactive", "deprecated", "retired", "disabled" }
            .Contains(status, StringComparer.OrdinalIgnoreCase)) return true;
        string? shutdownDate = ReadString(item, "shutdown_date") ?? ReadString(item, "deprecation_date");
        if (DateOnly.TryParse(shutdownDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date) &&
            date <= DateOnly.FromDateTime(DateTime.UtcNow)) return true;
        string? description = ReadString(item, "description");
        return description is not null && new[] { "deprecated", "retired", "no longer available" }
            .Any(term => description.Contains(term, StringComparison.OrdinalIgnoreCase));
    }

    private static AiModelCapability ClassifyCapabilities(JsonElement item, string id)
    {
        string normalized = id.ToLowerInvariant();
        if (normalized.Contains("embed", StringComparison.Ordinal) || normalized.Contains("rerank", StringComparison.Ordinal) ||
            normalized.Contains("whisper", StringComparison.Ordinal) || normalized.Contains("tts", StringComparison.Ordinal) ||
            normalized.Contains("audio", StringComparison.Ordinal) || normalized.Contains("moderation", StringComparison.Ordinal) ||
            normalized.Contains("imagegen", StringComparison.Ordinal) || normalized.Contains("image-generation", StringComparison.Ordinal))
            return AiModelCapability.None;

        AiModelCapability capabilities = AiModelCapability.TextGeneration;
        bool imageInput = normalized.Contains("vision", StringComparison.Ordinal) || normalized.Contains("-vl", StringComparison.Ordinal) ||
            normalized.Contains("llava", StringComparison.Ordinal) || normalized.Contains("pixtral", StringComparison.Ordinal);
        if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("architecture", out JsonElement architecture) &&
            architecture.ValueKind == JsonValueKind.Object && architecture.TryGetProperty("input_modalities", out JsonElement inputs) &&
            inputs.ValueKind == JsonValueKind.Array)
            imageInput |= inputs.EnumerateArray().Any(value => value.ValueKind == JsonValueKind.String && value.GetString() == "image");
        if (imageInput) capabilities |= AiModelCapability.ImageInput;
        return capabilities;
    }

    private static IEnumerable<AiProviderModel> OrderModelsNewestFirst(IEnumerable<AiProviderModel> models) =>
        models.OrderByDescending(model => model.CreatedUtc ?? 0)
            .ThenByDescending(model => GetModelVersion(model.Id))
            .ThenBy(model => model.Id, StringComparer.OrdinalIgnoreCase);

    private static decimal GetModelVersion(string id)
    {
        foreach (string segment in id.Split(['/', '-', '_', '.'], StringSplitOptions.RemoveEmptyEntries))
            if (decimal.TryParse(new string(segment.TakeWhile(char.IsAsciiDigit).ToArray()), NumberStyles.None,
                CultureInfo.InvariantCulture, out decimal version)) return version;
        return 0;
    }

    private static string BuildModelDetails(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object) return "Model returned by provider.";
        var details = new List<string>();
        foreach ((string property, string label) in new[]
        {
            ("description", "Description"), ("owned_by", "Owner"), ("context_length", "Context length"),
            ("context_window", "Context window"), ("max_completion_tokens", "Max completion tokens"),
            ("created", "Created (Unix)")
        })
        {
            if (!item.TryGetProperty(property, out JsonElement value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) continue;
            details.Add($"{label}: {(value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString())}");
        }
        if (item.TryGetProperty("architecture", out JsonElement architecture) && architecture.ValueKind == JsonValueKind.Object &&
            architecture.TryGetProperty("input_modalities", out JsonElement modalities))
            details.Add($"Input modalities: {modalities}");
        return details.Count == 0 ? "No additional model details were supplied by the provider." : string.Join(" | ", details);
    }

    public IChatClient CreateChatClient(AppCredentials credentials, string modelId)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelId);
        string apiKey = AiProviderKeyStore.GetApiKey(credentials, CredentialProviderName);
        if (string.IsNullOrWhiteSpace(apiKey) && IsAnonymousLocalProvider)
            apiKey = "ollama";
        else if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException($"Add your {CredentialProviderName} API key in Tools > AI Providers & Models first.");

        return new OpenAIClient(new ApiKeyCredential(apiKey),
            new OpenAIClientOptions { Endpoint = new Uri(ApiEndpoint) })
            .GetChatClient(modelId).AsIChatClient();
    }
}
