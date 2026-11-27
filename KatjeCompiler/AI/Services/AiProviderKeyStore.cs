namespace KatjeCompiler.AI.Services;

public static class AiProviderKeyStore
{
    private static readonly AiProviderVaultService SharedVault = new();

    public static bool SupportsProvider(string provider) => provider is
        "ChatGPT" or "Gemini" or "Imagen" or "Groq" or "DeepSeek" or "Mistral" or
        "Perplexity" or "Ollama" or "HuggingFace" or "OpenRouter" or "Anthropic" or "Cohere" or "Copilot";

    public static IReadOnlyList<string> GetAvailableKeyNames(AppCredentials credentials, string provider)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        return GetSharedKeyNames(provider);
    }

    public static string GetApiKey(AppCredentials credentials, string provider)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        string? selectedName = FindValue(credentials.SelectedProviderApiKeys, provider);
        return GetSharedApiKey(provider, selectedName) ?? string.Empty;
    }

    private static string[] GetSharedKeyNames(string provider)
    {
        AiProviderVaultDocument document = SharedVault.LoadDocument();
        string[] aliases = GetProviderAliases(provider);
        return document.Keys.Where(key => aliases.Contains(key.ProviderId, StringComparer.OrdinalIgnoreCase))
            .Select(key => key.Name).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static string? GetSharedApiKey(string provider, string? preferredName)
    {
        AiProviderVaultDocument document = SharedVault.LoadDocument();
        string[] aliases = GetProviderAliases(provider);
        foreach (string alias in aliases)
        {
            string? selected = preferredName ?? document.SelectedKeys.GetValueOrDefault(alias);
            AiProviderVaultKey? key = selected is null ? null : document.Keys.FirstOrDefault(item =>
                string.Equals(item.ProviderId, alias, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(item.Name, selected, StringComparison.OrdinalIgnoreCase));
            key ??= document.Keys.FirstOrDefault(item => string.Equals(item.ProviderId, alias, StringComparison.OrdinalIgnoreCase));
            if (key is not null) return key.Value;
        }
        return null;
    }

    private static string[] GetProviderAliases(string provider) => provider.ToUpperInvariant() switch
    {
        "OPENAI" or "CHATGPT" => ["ChatGPT", "OpenAI"],
        "GEMINI" or "IMAGEN" => ["Gemini", "Imagen"],
        _ => [provider]
    };

    private static string? FindValue(Dictionary<string, string>? values, string name)
    {
        if (values is null) return null;
        foreach ((string key, string value) in values)
            if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase)) return value;
        return null;
    }
}
