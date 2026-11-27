namespace KatjeCompiler.AI.Services.Providers;

public sealed class AnthropicProviderDefinition : IAiProviderDefinition
{
    private static readonly string[] SupportedVersions = ["2023-06-01"];
    private static readonly HttpClient ApiClient = new() { Timeout = TimeSpan.FromMinutes(3) };

    public AiProviderKey Key => AiProviderKey.Anthropic;
    public string CredentialProviderName => "Anthropic";
    public string DefaultApiEndpoint => "https://api.anthropic.com/v1";
    public string DefaultModelsEndpoint => $"{DefaultApiEndpoint}/models";
    public string ApiEndpoint => AiProviderVaultEndpoints.GetApiEndpoint(Key, DefaultApiEndpoint);
    public string ModelsEndpoint => AiProviderVaultEndpoints.GetModelsEndpoint(Key, DefaultModelsEndpoint);
    public bool IsAnonymousLocalProvider => false;
    public bool SupportsJsonResponseFormat => false;

    public async Task<AiProviderCatalogEntry> GetModelsAsync(HttpClient httpClient, AppCredentials credentials,
        CancellationToken cancellationToken = default)
    {
        string apiKey = AiProviderKeyStore.GetApiKey(credentials, CredentialProviderName);
        if (string.IsNullOrWhiteSpace(apiKey))
            return new AiProviderCatalogEntry(Key, [], "Anthropic API key is not configured in Tools > AI Providers & Models.");
        using var request = new HttpRequestMessage(HttpMethod.Get, ModelsEndpoint);
        request.Headers.TryAddWithoutValidation("x-api-key", apiKey);
        request.Headers.TryAddWithoutValidation("anthropic-version", SupportedVersions[0]);
        using HttpResponseMessage response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Anthropic returned HTTP {(int)response.StatusCode} while listing models.", null, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(body);
        if (!document.RootElement.TryGetProperty("data", out JsonElement models) || models.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Anthropic returned a model-list response without a data array.");
        AiProviderModel[] results = models.EnumerateArray()
            .Select(model =>
            {
                string? id = ReadString(model, "id");
                string? createdValue = ReadString(model, "created_at");
                long? created = DateTimeOffset.TryParse(createdValue, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal, out DateTimeOffset createdUtc) ? createdUtc.ToUnixTimeSeconds() : null;
                return string.IsNullOrWhiteSpace(id) ? null : new AiProviderModel(Key, id,
                    ReadString(model, "display_name") ?? id,
                    createdValue is not null ? $"Created: {createdValue}" : "Anthropic Messages API model.",
                    AiModelCapability.TextGeneration | (id.Contains("vision", StringComparison.OrdinalIgnoreCase)
                        ? AiModelCapability.ImageInput : AiModelCapability.None), created);
            })
            .Where(model => model is not null)
            .Cast<AiProviderModel>()
            .OrderByDescending(model => model.Id, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return new AiProviderCatalogEntry(Key, results);
    }

    public async Task<string> GenerateResponseAsync(AppCredentials credentials, string modelId, string systemInstructions,
        string prompt, bool jsonOutput = false, byte[]? imageBytes = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelId);
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        string apiKey = AiProviderKeyStore.GetApiKey(credentials, CredentialProviderName);
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Add an Anthropic API key in the Providers manager first.");
        systemInstructions = CurrentAiContext.AddFreshnessInstructions(systemInstructions);
        AiTaskContext.Current?.AddInteractionMessage("System", systemInstructions);
        AiTaskContext.Current?.AddInteractionMessage("User", imageBytes is { Length: > 0 }
            ? $"{prompt}{Environment.NewLine}[Image attached: {imageBytes.Length:N0} bytes]" : prompt);
        object[] content = imageBytes is { Length: > 0 }
            ? [new { type = "text", text = prompt }, new { type = "image", source = new
                { type = "base64", media_type = "image/png", data = Convert.ToBase64String(imageBytes) } }]
            : [new { type = "text", text = prompt }];
        var payload = new { model = modelId, max_tokens = 5000, system = systemInstructions, messages = new[] { new { role = "user", content } } };
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{ApiEndpoint}/messages")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        request.Headers.TryAddWithoutValidation("x-api-key", apiKey);
        request.Headers.TryAddWithoutValidation("anthropic-version", SupportedVersions[0]);
        AiTaskContext.Current?.ReportProgress($"Sending request to {Key}/{modelId}.");
        AiTaskContext.Current?.ReportProgress($"Waiting for {Key}/{modelId} to respond.");
        using HttpResponseMessage response = await ApiClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Anthropic Messages API returned HTTP {(int)response.StatusCode}.", null, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(body);
        if (!document.RootElement.TryGetProperty("content", out JsonElement blocks) || blocks.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Anthropic returned a response without content blocks.");
        string result = string.Join(Environment.NewLine, blocks.EnumerateArray()
            .Where(block => ReadString(block, "type") == "text")
            .Select(block => ReadString(block, "text"))
            .Where(text => !string.IsNullOrEmpty(text)));
        if (string.IsNullOrWhiteSpace(result)) throw new InvalidDataException("Anthropic returned no text content.");
        AiTaskContext.Current?.ReportProgress($"Received a {result.Length:N0}-character response from {Key}/{modelId}.");
        AiTaskContext.Current?.AddInteractionMessage("Assistant", result);
        return result;
    }

    public IChatClient CreateChatClient(AppCredentials credentials, string modelId) =>
        throw new NotSupportedException("Anthropic requests use the provider's Messages API adapter.");

    private static string? ReadString(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;
}
