namespace KatjeCompiler.AI.Services.Providers;

public sealed class DeepSeekProviderDefinition() : OpenAiCompatibleProviderDefinition(
    AiProviderKey.DeepSeek, "DeepSeek", "https://api.deepseek.com/v1",
    modelsEndpoint: "https://api.deepseek.com/models");
