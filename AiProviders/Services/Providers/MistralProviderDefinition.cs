namespace KatjeCompiler.AI.Providers;

public sealed class MistralProviderDefinition() : OpenAiCompatibleProviderDefinition(
    AiProviderKey.Mistral, "Mistral", "https://api.mistral.ai/v1");
