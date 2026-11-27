namespace KatjeCompiler.AI.Services.Providers;

public interface IAiProviderDefinition
{
    AiProviderKey Key { get; }
    string CredentialProviderName { get; }
    string DefaultApiEndpoint { get; }
    string DefaultModelsEndpoint { get; }
    string ApiEndpoint { get; }
    string ModelsEndpoint { get; }
    bool IsAnonymousLocalProvider { get; }
    bool SupportsJsonResponseFormat { get; }
    Task<AiProviderCatalogEntry> GetModelsAsync(HttpClient httpClient, AppCredentials credentials,
        CancellationToken cancellationToken = default);
    async Task<string> GenerateResponseAsync(AppCredentials credentials, string modelId, string systemInstructions,
        string prompt, bool jsonOutput = false, byte[]? imageBytes = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelId);
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        systemInstructions = CurrentAiContext.AddFreshnessInstructions(systemInstructions);
        AiTaskContext.Current?.AddInteractionMessage("System", systemInstructions);
        AiTaskContext.Current?.AddInteractionMessage("User", imageBytes is { Length: > 0 }
            ? $"{prompt}{Environment.NewLine}[Image attached: {imageBytes.Length:N0} bytes]" : prompt);
        Log.Debug("AI request to {Provider}/{ModelId}. System instruction characters: {SystemInstructionLength}; prompt characters: {PromptLength}; image attached: {ImageAttached}",
            Key, modelId, systemInstructions.Length, prompt.Length, imageBytes is { Length: > 0 });
        using IChatClient client = CreateChatClient(credentials, modelId);
        ChatOptions? options = jsonOutput && SupportsJsonResponseFormat
            ? new ChatOptions { ResponseFormat = ChatResponseFormat.Json }
            : null;
        IReadOnlyList<ChatMessage> messages = imageBytes is { Length: > 0 }
            ? [new ChatMessage(ChatRole.System, systemInstructions),
                new ChatMessage(ChatRole.User, [new TextContent(prompt), new DataContent(imageBytes, "image/png")])]
            : [new ChatMessage(ChatRole.System, systemInstructions), new ChatMessage(ChatRole.User, prompt)];
        AiTaskContext.Current?.ReportProgress($"Sending request to {Key}/{modelId}.");
        AiTaskContext.Current?.ReportProgress($"Waiting for {Key}/{modelId} to respond.");
        ChatResponse response = await client.GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
        AiTaskContext.Current?.ReportProgress($"Received a {response.Text.Length:N0}-character response from {Key}/{modelId}.");
        AiTaskContext.Current?.AddInteractionMessage("Assistant", response.Text);
        Log.Debug("AI response from {Provider}/{ModelId}: {ResponseCharacters} characters", Key, modelId, response.Text.Length);
        return response.Text;
    }
    Task<string> GenerateResponseWithWebSearchAsync(AppCredentials credentials, string modelId, string systemInstructions,
        string prompt, CancellationToken cancellationToken = default) =>
        GenerateResponseAsync(credentials, modelId, systemInstructions, prompt, cancellationToken: cancellationToken);
    Task<string> GenerateResponseWithAudioAsync(AppCredentials credentials, string modelId, string systemInstructions,
        string prompt, byte[] audioBytes, string mediaType, CancellationToken cancellationToken = default) =>
        Task.FromException<string>(new NotSupportedException($"{Key} does not support audio input through this application."));
    Task<byte[]> GenerateImageAsync(AppCredentials credentials, string modelId, string prompt, string aspectRatio,
        CancellationToken cancellationToken = default, byte[]? referenceImageBytes = null) =>
        Task.FromException<byte[]>(new NotSupportedException($"{Key} does not support image generation through this application."));
    IChatClient CreateChatClient(AppCredentials credentials, string modelId);
}
