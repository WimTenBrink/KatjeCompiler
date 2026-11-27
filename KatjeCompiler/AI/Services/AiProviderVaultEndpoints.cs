namespace KatjeCompiler.AI.Services;

public static class AiProviderVaultEndpoints
{
    public static string GetApiEndpoint(AiProviderKey provider, string defaultValue) =>
        GetEndpoint(provider, defaultValue, models: false);

    public static string GetModelsEndpoint(AiProviderKey provider, string defaultValue) =>
        GetEndpoint(provider, defaultValue, models: true);

    private static string GetEndpoint(AiProviderKey provider, string defaultValue, bool models)
    {
        AiProviderVaultProvider? configured = new AiProviderVaultService().LoadDocument().Providers.FirstOrDefault(item =>
            string.Equals(item.Id, provider.ToString(), StringComparison.OrdinalIgnoreCase));
        string? endpoint = models ? configured?.ModelsEndpoint : configured?.Endpoint;
        return string.IsNullOrWhiteSpace(endpoint) ? defaultValue : endpoint;
    }
}
