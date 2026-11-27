namespace KatjeCompiler.AI.Services;

public interface IAiProviderSettings
{
    string OpenAiApiKey { get; set; }
    string GeminiApiKey { get; set; }
    string GroqApiKey { get; set; }
    Dictionary<string, Dictionary<string, string>> ProviderApiKeys { get; set; }
    Dictionary<string, string> SelectedProviderApiKeys { get; set; }
    Dictionary<string, string> DefaultTextModels { get; set; }
    Dictionary<string, string> DefaultVisionModels { get; set; }
    Dictionary<string, string> DefaultImageModels { get; set; }
    Dictionary<string, string> DefaultProviders { get; set; }
}

public interface IAiProviderSettingsStore
{
    IAiProviderSettings Load();
    void Save(IAiProviderSettings settings);
}

public interface IAiImageProcessor
{
    byte[] ResizeToMaximumHeightPng(byte[] imageBytes);
}
