namespace KatjeCompiler.AI.Services.Providers;

public sealed class CohereProviderDefinition() : OpenAiCompatibleProviderDefinition(
    AiProviderKey.Cohere, "Cohere", "https://api.cohere.com/compatibility/v1", modelsEndpoint: "https://api.cohere.com/v1/models?endpoint=chat");
