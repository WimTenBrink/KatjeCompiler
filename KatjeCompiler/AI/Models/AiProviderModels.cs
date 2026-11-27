namespace KatjeCompiler.AI.Models;

public enum AiProviderKey
{
    OpenAI,
    Gemini,
    Groq,
    DeepSeek,
    Mistral,
    Perplexity,
    Ollama,
    HuggingFace,
    OpenRouter,
    Anthropic,
    Cohere,
    Copilot
}

[Flags]
public enum AiModelCapability
{
    None = 0,
    TextGeneration = 1,
    ImageGeneration = 2,
    ImageInput = 4
}

public sealed record AiProviderModel(
    AiProviderKey Provider,
    string Id,
    string DisplayName,
    string Details,
    AiModelCapability Capabilities,
    long? CreatedUtc = null);

public sealed record AiProviderCatalogEntry(
    AiProviderKey Provider,
    IReadOnlyList<AiProviderModel> Models,
    string? Error = null);

public sealed record AiProviderCatalog(IReadOnlyList<AiProviderCatalogEntry> Providers);
