namespace KatjeCompiler.AI.Services.Providers;

public sealed class HuggingFaceProviderDefinition() : OpenAiCompatibleProviderDefinition(
    AiProviderKey.HuggingFace, "HuggingFace", "https://router.huggingface.co/v1", supportsJsonResponseFormat: false);
