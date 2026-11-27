namespace KatjeCompiler.AI.Providers;

public sealed class OpenRouterProviderDefinition() : OpenAiCompatibleProviderDefinition(
    AiProviderKey.OpenRouter, "OpenRouter", "https://openrouter.ai/api/v1");
