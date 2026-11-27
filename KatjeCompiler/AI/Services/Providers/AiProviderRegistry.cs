namespace KatjeCompiler.AI.Services.Providers;

public static class AiProviderRegistry
{
    private static readonly IReadOnlyDictionary<AiProviderKey, IAiProviderDefinition> Definitions =
        new IAiProviderDefinition[]
        {
            new OpenAiProviderDefinition(),
            new GeminiProviderDefinition(),
            new GroqProviderDefinition(),
            new DeepSeekProviderDefinition(),
            new MistralProviderDefinition(),
            new PerplexityProviderDefinition(),
            new OllamaProviderDefinition(),
            new HuggingFaceProviderDefinition(),
            new OpenRouterProviderDefinition(),
            new AnthropicProviderDefinition(),
            new CohereProviderDefinition(),
            new CopilotProviderDefinition()
        }.ToDictionary(provider => provider.Key);
    private static readonly IReadOnlyCollection<IAiProviderDefinition> AllDefinitions = Definitions.Values.ToArray();

    public static IReadOnlyCollection<IAiProviderDefinition> All => AllDefinitions;

    public static IAiProviderDefinition Get(AiProviderKey provider) => Definitions.TryGetValue(provider, out IAiProviderDefinition? definition)
        ? definition
        : throw new ArgumentOutOfRangeException(nameof(provider), provider, "No provider definition is registered.");
}
