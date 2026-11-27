namespace KatjeCompiler.AI.Providers;

public sealed class PerplexityProviderDefinition() : OpenAiCompatibleProviderDefinition(
    AiProviderKey.Perplexity, "Perplexity", "https://api.perplexity.ai", supportsJsonResponseFormat: false);
