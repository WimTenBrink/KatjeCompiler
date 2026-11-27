namespace KatjeCompiler.AI.Models;

public sealed class AiProviderVaultDocument
{
    public int SchemaVersion { get; set; } = 1;
    public List<AiProviderVaultProvider> Providers { get; set; } = [];
    public List<AiProviderVaultModel> Models { get; set; } = [];
    public List<AiProviderVaultKey> Keys { get; set; } = [];
    public Dictionary<string, string> SelectedKeys { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> DefaultTextModels { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> DefaultVisionModels { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> DefaultImageModels { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> DefaultProviders { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, AiTaskProviderSelection> TaskDefaults { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string ManagerMinimumLogLevel { get; set; } = "Debug";
}

public sealed class AiTaskProviderSelection
{
    public string ProviderId { get; set; } = string.Empty;
    public string ModelId { get; set; } = string.Empty;
}

public sealed class AiProviderVaultProvider
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Endpoint { get; set; } = string.Empty;
    public string ModelsEndpoint { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public bool SupportsFreeUsage { get; set; }
    public bool SupportsPaidUsage { get; set; }
    public string AuthenticationMode { get; set; } = "API key";
    public string WebsiteUrl { get; set; } = string.Empty;
    public string LoginUrl { get; set; } = string.Empty;
    public string FreeUsageDetails { get; set; } = string.Empty;
    public string PaidUsageDetails { get; set; } = string.Empty;
    public string ApiCompatibility { get; set; } = "Unknown";
    public List<string> SourceUrls { get; set; } = [];
}

public sealed class AiProviderVaultModel
{
    public string ProviderId { get; set; } = string.Empty;
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public AiModelCapability Capabilities { get; set; }
    public bool ChatEnabled { get; set; } = true;
    public bool IsObsolete { get; set; }
    public bool IsFavorite { get; set; }
    public DateTimeOffset? ProviderCreatedUtc { get; set; }
    public DateTimeOffset AddedUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class AiProviderVaultKey
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string ProviderId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}

public enum AiModelGroup
{
    TextGeneration,
    ImageInput,
    ImageGeneration,
    Other
}

public static class AiModelGroups
{
    public static AiModelGroup GetGroup(AiModelCapability capabilities) =>
        capabilities.HasFlag(AiModelCapability.ImageGeneration) ? AiModelGroup.ImageGeneration :
        capabilities.HasFlag(AiModelCapability.ImageInput) ? AiModelGroup.ImageInput :
        capabilities.HasFlag(AiModelCapability.TextGeneration) ? AiModelGroup.TextGeneration : AiModelGroup.Other;

    public static bool MatchesGroup(AiModelCapability capabilities, AiModelGroup group) => group switch
    {
        AiModelGroup.TextGeneration => capabilities.HasFlag(AiModelCapability.TextGeneration),
        AiModelGroup.ImageInput => capabilities.HasFlag(AiModelCapability.ImageInput),
        AiModelGroup.ImageGeneration => capabilities.HasFlag(AiModelCapability.ImageGeneration),
        _ => capabilities == AiModelCapability.None
    };

    public static bool TryResolveRuntimeProvider(string providerId, out AiProviderKey provider)
    {
        if (string.Equals(providerId, "ChatGPT", StringComparison.OrdinalIgnoreCase))
        {
            provider = AiProviderKey.OpenAI;
            return true;
        }
        if (string.Equals(providerId, "Imagen", StringComparison.OrdinalIgnoreCase))
        {
            provider = AiProviderKey.Gemini;
            return true;
        }
        return Enum.TryParse(providerId, ignoreCase: true, out provider) && Enum.IsDefined(provider);
    }
}
