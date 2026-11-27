namespace KatjeCompiler.AI.Services.Providers;

public sealed class OpenAiProviderDefinition() : OpenAiCompatibleProviderDefinition(
    AiProviderKey.OpenAI, "ChatGPT", "https://api.openai.com/v1"), IAiProviderDefinition
{
    public override async Task<AiProviderCatalogEntry> GetModelsAsync(HttpClient httpClient,
        AppCredentials credentials, CancellationToken cancellationToken = default)
    {
        AiProviderCatalogEntry entry = await base.GetModelsAsync(httpClient, credentials, cancellationToken).ConfigureAwait(false);
        if (entry.Error is not null) return entry;
        return entry with { Models = entry.Models.Select(model => model with
        {
            Capabilities = ClassifyOpenAiModel(model.Id)
        }).ToArray() };
    }

    public async Task<string> GenerateResponseAsync(AppCredentials credentials, string modelId, string systemInstructions,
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
        string apiKey = AiProviderKeyStore.GetApiKey(credentials, CredentialProviderName);
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Add your OpenAI API key in Tools > AI Providers & Models first.");

        string requestPrompt = jsonOutput ? $"Return the complete response as valid JSON.\r\n{prompt}" : prompt;
        object input = requestPrompt;
        if (imageBytes is { Length: > 0 })
        {
            string imageDataUrl = $"data:image/png;base64,{Convert.ToBase64String(imageBytes)}";
            input = new object[]
            {
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "input_text", text = requestPrompt },
                        new { type = "input_image", image_url = imageDataUrl }
                    }
                }
            };
        }
        var requestBody = new Dictionary<string, object>
        {
            ["model"] = modelId,
            ["instructions"] = systemInstructions,
            ["input"] = input,
            ["max_output_tokens"] = 5000
        };
        if (jsonOutput) requestBody["text"] = new { format = new { type = "json_object" } };
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{ApiEndpoint}/responses")
        {
            Content = new StringContent(JsonSerializer.Serialize(requestBody), Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        AiTaskContext.Current?.ReportProgress($"Sending request to {Key}/{modelId}.");
        AiTaskContext.Current?.ReportProgress($"Waiting for {Key}/{modelId} to respond.");
        using HttpResponseMessage response = await HttpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        string responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            string detail = "No error details were returned.";
            try
            {
                using JsonDocument errorDocument = JsonDocument.Parse(responseBody);
                if (errorDocument.RootElement.TryGetProperty("error", out JsonElement error) &&
                    error.TryGetProperty("message", out JsonElement message) && message.ValueKind == JsonValueKind.String)
                    detail = message.GetString()!;
            }
            catch (JsonException)
            {
                detail = "OpenAI returned an unreadable error response.";
            }
            throw new HttpRequestException($"OpenAI Responses API returned {(int)response.StatusCode}: {detail}", null, response.StatusCode);
        }

        using JsonDocument resultDocument = JsonDocument.Parse(responseBody);
        JsonElement result = resultDocument.RootElement;
        if (result.TryGetProperty("status", out JsonElement status) &&
            status.ValueKind == JsonValueKind.String && status.GetString() != "completed")
            throw new InvalidOperationException($"OpenAI response did not complete successfully (status: {status.GetString()}).");
        var output = new StringBuilder();
        if (result.TryGetProperty("output", out JsonElement items) && items.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in items.EnumerateArray())
            {
                if (!item.TryGetProperty("content", out JsonElement content) || content.ValueKind != JsonValueKind.Array) continue;
                foreach (JsonElement part in content.EnumerateArray())
                {
                    string? type = part.TryGetProperty("type", out JsonElement partType) ? partType.GetString() : null;
                    if (type == "refusal") throw new InvalidOperationException("OpenAI declined the request under its content policy.");
                    if (type == "output_text" && part.TryGetProperty("text", out JsonElement text)) output.Append(text.GetString());
                }
            }
        }
        if (output.Length == 0) throw new InvalidOperationException("OpenAI returned no text output.");
        string responseText = output.ToString();
        AiTaskContext.Current?.ReportProgress($"Received a {responseText.Length:N0}-character response from {Key}/{modelId}.");
        AiTaskContext.Current?.AddInteractionMessage("Assistant", responseText);
        Log.Debug("AI response from {Provider}/{ModelId}: {ResponseCharacters} characters", Key, modelId, responseText.Length);
        return responseText;
    }

    public async Task<byte[]> GenerateImageAsync(AppCredentials credentials, string modelId, string prompt,
        string aspectRatio, CancellationToken cancellationToken = default, byte[]? referenceImageBytes = null)
    {
        string apiKey = AiProviderKeyStore.GetApiKey(credentials, CredentialProviderName);
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Add your OpenAI API key in Tools > AI Providers & Models first.");
        if (referenceImageBytes is { Length: > 0 })
        {
            AiTaskContext.Current?.ReportProgress($"Sending image-edit request to {Key}/{modelId}.");
            Log.Debug("AI image-edit request to {Provider}/{ModelId}; prompt characters {PromptLength}; aspect ratio {AspectRatio}; reference image bytes {ImageBytes}",
                Key, modelId, prompt.Length, aspectRatio, referenceImageBytes.Length);
            AiTaskContext.Current?.ReportProgress($"Waiting for {Key}/{modelId} to finish editing the image.");
            byte[] editedImage = await EditImageAsync(apiKey, modelId, prompt, aspectRatio, referenceImageBytes, cancellationToken)
                .ConfigureAwait(false);
            AiTaskContext.Current?.ReportProgress($"Image edit completed; received {editedImage.Length:N0} bytes.");
            AiTaskContext.Current?.AddInteractionMessage("Assistant", $"Image edit completed; returned {editedImage.Length:N0} image bytes.");
            Log.Debug("AI image-edit response from {Provider}/{ModelId}: {ImageBytes} bytes", Key, modelId, editedImage.Length);
            return editedImage;
        }
        Log.Debug("AI image request to {Provider}/{ModelId}; prompt characters {PromptLength}; aspect ratio {AspectRatio}; reference image bytes {ImageBytes}",
            Key, modelId, prompt.Length, aspectRatio, referenceImageBytes?.Length ?? 0);
        AiTaskContext.Current?.ReportProgress($"Sending image-generation request to {Key}/{modelId}.");
        var client = new OpenAIClient(apiKey).GetImageClient(modelId);
        GeneratedImageSize size = GetSupportedSize(modelId, aspectRatio);
        AiTaskContext.Current?.ReportProgress($"Waiting for {Key}/{modelId} to generate the image.");
        ClientResult<OpenAiGeneratedImage> result = await client.GenerateImageAsync(prompt,
            new OpenAiImageGenerationOptions { Size = size, Quality = "high" }, cancellationToken).ConfigureAwait(false);
        byte[] imageBytes = result.Value.ImageBytes.ToArray();
        AiTaskContext.Current?.ReportProgress($"Image generation completed; received {imageBytes.Length:N0} bytes.");
        AiTaskContext.Current?.AddInteractionMessage("Assistant", $"Image generation completed; returned {imageBytes.Length:N0} image bytes.");
        Log.Debug("AI image response from {Provider}/{ModelId}: {ImageBytes} bytes", Key, modelId, imageBytes.Length);
        return imageBytes;
    }

    private static async Task<byte[]> EditImageAsync(string apiKey, string modelId, string prompt, string aspectRatio,
        byte[] referenceImageBytes, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/images/edits");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        using var content = new MultipartFormDataContent();
        content.Add(new StringContent(modelId), "model");
        content.Add(new StringContent(prompt), "prompt");
        content.Add(new StringContent(GetEditSize(modelId, aspectRatio)), "size");
        content.Add(new StringContent("high"), "quality");
        var imageContent = new ByteArrayContent(referenceImageBytes);
        imageContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        content.Add(imageContent, "image", "origin.png");
        request.Content = content;
        using HttpResponseMessage response = await HttpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        string responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"OpenAI image edit returned {(int)response.StatusCode}: {ReadApiError(responseBody)}",
                null, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(responseBody);
        string? encodedImage = document.RootElement.TryGetProperty("data", out JsonElement data) &&
            data.ValueKind == JsonValueKind.Array && data.GetArrayLength() > 0 &&
            data[0].TryGetProperty("b64_json", out JsonElement encoded) && encoded.ValueKind == JsonValueKind.String
                ? encoded.GetString() : null;
        return !string.IsNullOrWhiteSpace(encodedImage)
            ? Convert.FromBase64String(encodedImage)
            : throw new InvalidOperationException("OpenAI image edit returned no base64 image data.");
    }

    private static string GetEditSize(string modelId, string aspectRatio)
    {
        string[] dimensions = aspectRatio.Split(':', StringSplitOptions.TrimEntries);
        if (dimensions.Length != 2 || !double.TryParse(dimensions[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double width) ||
            !double.TryParse(dimensions[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double height) || width <= 0 || height <= 0)
            throw new ArgumentException("Aspect ratio must be expressed as positive width:height values.", nameof(aspectRatio));
        double ratio = width / height;
        if (modelId.Equals("dall-e-3", StringComparison.OrdinalIgnoreCase))
            return ratio < 0.9 ? "1024x1792" : ratio > 1.1 ? "1792x1024" : "1024x1024";
        if (Math.Abs(ratio - 1) < 0.02) return "1024x1024";
        return ratio < 1 ? "1024x1536" : "1536x1024";
    }

    private static string ReadApiError(string responseBody)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(responseBody);
            if (document.RootElement.TryGetProperty("error", out JsonElement error) &&
                error.TryGetProperty("message", out JsonElement message) && message.ValueKind == JsonValueKind.String)
                return message.GetString()!;
        }
        catch (JsonException)
        {
            return "The provider returned an unreadable error response.";
        }
        return "No error details were returned.";
    }

    private static GeneratedImageSize GetSupportedSize(string modelId, string aspectRatio)
    {
        double targetRatio = ParseAspectRatio(aspectRatio);
        bool portrait = targetRatio < 1;
        if (modelId.Equals("dall-e-3", StringComparison.OrdinalIgnoreCase))
            return portrait ? GeneratedImageSize.W1024xH1792 : targetRatio > 1.1
                ? GeneratedImageSize.W1792xH1024 : GeneratedImageSize.W1024xH1024;
        if (Math.Abs(targetRatio - 1) < 0.02) return GeneratedImageSize.W1024xH1024;
        return portrait ? new GeneratedImageSize(1024, 1536) : new GeneratedImageSize(1536, 1024);
    }

    private static double ParseAspectRatio(string aspectRatio)
    {
        string[] parts = aspectRatio.Split(':', StringSplitOptions.TrimEntries);
        if (parts.Length != 2 || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double width) ||
            !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double height) ||
            width <= 0 || height <= 0)
            throw new ArgumentException("Aspect ratio must be expressed as positive width:height values.", nameof(aspectRatio));
        return width / height;
    }

    private static readonly HttpClient HttpClient = new();

    private static AiModelCapability ClassifyOpenAiModel(string id)
    {
        string model = id.ToLowerInvariant();
        if (model.StartsWith("gpt-image-", StringComparison.Ordinal) || model.StartsWith("dall-e-", StringComparison.Ordinal))
            return AiModelCapability.ImageGeneration;
        if (model.Contains("embed", StringComparison.Ordinal) || model.Contains("moderation", StringComparison.Ordinal) ||
            model.Contains("whisper", StringComparison.Ordinal) || model.Contains("transcribe", StringComparison.Ordinal) ||
            model.Contains("audio", StringComparison.Ordinal) || model.Contains("tts", StringComparison.Ordinal))
            return AiModelCapability.None;
        bool chat = model.StartsWith("gpt-", StringComparison.Ordinal) || model.StartsWith("chatgpt-", StringComparison.Ordinal) ||
            model.StartsWith("o1", StringComparison.Ordinal) || model.StartsWith("o3", StringComparison.Ordinal) ||
            model.StartsWith("o4", StringComparison.Ordinal);
        if (!chat) return AiModelCapability.None;
        AiModelCapability result = AiModelCapability.TextGeneration;
        if (model.StartsWith("gpt-4o", StringComparison.Ordinal) || model.StartsWith("gpt-4.1", StringComparison.Ordinal) ||
            model.StartsWith("gpt-5", StringComparison.Ordinal) || model.StartsWith("o1", StringComparison.Ordinal) ||
            model.StartsWith("o3", StringComparison.Ordinal) || model.StartsWith("o4", StringComparison.Ordinal))
            result |= AiModelCapability.ImageInput;
        return result;
    }
}
