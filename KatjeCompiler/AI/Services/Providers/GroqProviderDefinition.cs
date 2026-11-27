namespace KatjeCompiler.AI.Services.Providers;

public sealed class GroqProviderDefinition() : OpenAiCompatibleProviderDefinition(
    AiProviderKey.Groq, "Groq", "https://api.groq.com/openai/v1", supportsJsonResponseFormat: true)
{
    public override async Task<AiProviderCatalogEntry> GetModelsAsync(HttpClient httpClient,
        AppCredentials credentials, CancellationToken cancellationToken = default)
    {
        AiProviderCatalogEntry entry = await base.GetModelsAsync(httpClient, credentials, cancellationToken).ConfigureAwait(false);
        if (entry.Error is not null) return entry;
        return entry with { Models = entry.Models.Select(model => model with
        {
            Capabilities = ClassifyGroqModel(model.Id, model.Capabilities)
        }).ToArray() };
    }

    private static AiModelCapability ClassifyGroqModel(string id, AiModelCapability inferred)
    {
        string model = id.ToLowerInvariant();
        if (new[] { "whisper", "transcrib", "tts", "speech", "orpheus", "prompt-guard", "safeguard", "embedding" }
            .Any(token => model.Contains(token, StringComparison.Ordinal)))
            return AiModelCapability.None;
        AiModelCapability result = AiModelCapability.TextGeneration;
        if (inferred.HasFlag(AiModelCapability.ImageInput) || model.Contains("vision", StringComparison.Ordinal) ||
            model.Contains("llava", StringComparison.Ordinal))
            result |= AiModelCapability.ImageInput;
        return result;
    }
}
