namespace KatjeCompiler.AI.Services.Providers;

public sealed class CopilotProviderDefinition() : OpenAiCompatibleProviderDefinition(
    AiProviderKey.Copilot, "Copilot", "https://api.githubcopilot.com", supportsJsonResponseFormat: false);
