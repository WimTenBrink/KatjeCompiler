namespace KatjeCompiler.AI.Services.Providers;

public sealed class GeminiProviderDefinition : IAiProviderDefinition
{
    private const string VideoModelId = "gemini-omni-1.2-flash";
    private const string GeminiApiVersion = "v1beta";
    private const string InteractionsEndpoint = "https://generativelanguage.googleapis.com/v1beta/interactions";
    private static readonly TimeSpan GenerationRequestTimeout = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan VideoRequestTimeout = TimeSpan.FromMinutes(10);
    private static readonly HttpClient VideoHttpClient = new() { Timeout = VideoRequestTimeout };

    private static Client CreateGeminiClient(string apiKey) => new(apiKey: apiKey,
        httpOptions: new GeminiHttpOptions { ApiVersion = GeminiApiVersion, Timeout = (int)GenerationRequestTimeout.TotalMilliseconds });

    private static string NormalizeModelId(string modelId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelId);
        string normalized = modelId.Trim();
        return normalized.StartsWith("models/", StringComparison.OrdinalIgnoreCase) ? normalized[7..] : normalized;
    }

    public AiProviderKey Key => AiProviderKey.Gemini;
    public string CredentialProviderName => "Gemini";
    public string DefaultApiEndpoint => "https://generativelanguage.googleapis.com/v1beta";
    public string DefaultModelsEndpoint => $"{DefaultApiEndpoint}/models";
    public string ApiEndpoint => AiProviderVaultEndpoints.GetApiEndpoint(Key, DefaultApiEndpoint);
    public string ModelsEndpoint => AiProviderVaultEndpoints.GetModelsEndpoint(Key, DefaultModelsEndpoint);
    public bool IsAnonymousLocalProvider => false;
    public bool SupportsJsonResponseFormat => true;

    public async Task<AiProviderCatalogEntry> GetModelsAsync(HttpClient httpClient, AppCredentials credentials,
        CancellationToken cancellationToken = default)
    {
        string apiKey = AiProviderKeyStore.GetApiKey(credentials, CredentialProviderName);
        if (string.IsNullOrWhiteSpace(apiKey))
            return new AiProviderCatalogEntry(Key, [], "API key is not configured in Tools > AI Providers & Models.");

        try
        {
            var discovered = new List<AiProviderModel>();
            string? pageToken = null;
            do
            {
                string url = $"{ModelsEndpoint}?pageSize=1000" +
                    (string.IsNullOrWhiteSpace(pageToken) ? string.Empty : $"&pageToken={Uri.EscapeDataString(pageToken)}");
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);
                using HttpResponseMessage response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
                string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                    throw new HttpRequestException($"Gemini returned HTTP {(int)response.StatusCode} while listing models.", null, response.StatusCode);
                using JsonDocument document = JsonDocument.Parse(body);
                JsonElement root = document.RootElement;
                if (!root.TryGetProperty("models", out JsonElement models) || models.ValueKind != JsonValueKind.Array)
                    throw new InvalidDataException("Gemini returned a model-list response without a models array.");
                if (root.TryGetProperty("models", out models) && models.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement item in models.EnumerateArray())
                    {
                        if (!item.TryGetProperty("name", out JsonElement nameElement) || nameElement.ValueKind != JsonValueKind.String)
                            continue;
                        string rawName = nameElement.GetString() ?? string.Empty;
                        if (string.IsNullOrWhiteSpace(rawName)) continue;
                        string id = rawName.StartsWith("models/", StringComparison.Ordinal) ? rawName[7..] : rawName;
                        string[] methods = ReadStringArray(item, "supportedGenerationMethods");
                        string[] inputModalities = ReadStringArray(item, "inputModalities");
                        string[] outputModalities = ReadStringArray(item, "outputModalities");
                        AiModelCapability capabilities = ClassifyGeminiModel(id, methods, inputModalities, outputModalities);
                        var detailParts = new List<string>();
                        AddDetail(detailParts, "Description", ReadString(item, "description"));
                        AddDetail(detailParts, "Base model", ReadString(item, "baseModelId"));
                        AddDetail(detailParts, "Version", ReadString(item, "version"));
                        AddDetail(detailParts, "Input tokens", ReadLong(item, "inputTokenLimit")?.ToString(CultureInfo.InvariantCulture));
                        AddDetail(detailParts, "Output tokens", ReadLong(item, "outputTokenLimit")?.ToString(CultureInfo.InvariantCulture));
                        AddDetail(detailParts, "Supported methods", string.Join(", ", methods));
                        AddDetail(detailParts, "Input modalities", string.Join(", ", inputModalities));
                        AddDetail(detailParts, "Output modalities", string.Join(", ", outputModalities));
                        string details = detailParts.Count == 0 ? "Google did not provide additional model details." : string.Join(" | ", detailParts);
                        discovered.Add(new AiProviderModel(Key, id, ReadString(item, "displayName") ?? id,
                            details, capabilities, ReadLong(item, "created")));
                    }
                }
                string? nextPageToken = ReadString(root, "nextPageToken");
                if (string.IsNullOrWhiteSpace(nextPageToken)) break;
                if (string.Equals(nextPageToken, pageToken, StringComparison.Ordinal))
                    throw new InvalidDataException("Gemini repeated a model-list pagination token.");
                pageToken = nextPageToken;
            } while (true);

            return new AiProviderCatalogEntry(Key, discovered.OrderByDescending(model => model.CreatedUtc ?? 0)
                .ThenByDescending(model => model.Id, StringComparer.OrdinalIgnoreCase).ToArray());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            Log.Warning(exception, "Unable to load available models from {Provider}", Key);
            return new AiProviderCatalogEntry(Key, [], exception.Message);
        }
    }

    private static AiModelCapability ClassifyGeminiModel(string id, IReadOnlyCollection<string> methods,
        IReadOnlyCollection<string> inputModalities, IReadOnlyCollection<string> outputModalities)
    {
        string normalized = id.ToLowerInvariant();
        bool imageGeneration = outputModalities.Contains("IMAGE", StringComparer.OrdinalIgnoreCase) ||
            normalized.Contains("image", StringComparison.Ordinal) || normalized.Contains("nano-banana", StringComparison.Ordinal) ||
            normalized.Contains("imagen", StringComparison.Ordinal);
        bool specialized = new[] { "embedding", "native-audio", "-audio", "-tts", "transcrib", "-live", "lyria", "robotics", "aqa", "computer-use" }
            .Any(token => normalized.Contains(token, StringComparison.Ordinal));
        bool content = methods.Contains("generateContent", StringComparer.OrdinalIgnoreCase);
        AiModelCapability capabilities = AiModelCapability.None;
        if (content && !specialized && !imageGeneration) capabilities |= AiModelCapability.TextGeneration;
        if (imageGeneration) capabilities |= AiModelCapability.ImageGeneration;
        if (inputModalities.Contains("IMAGE", StringComparer.OrdinalIgnoreCase) ||
            (normalized.StartsWith("gemini-", StringComparison.Ordinal) && content && !specialized && !imageGeneration))
            capabilities |= AiModelCapability.ImageInput;
        return capabilities;
    }

    private static string[] ReadStringArray(JsonElement root, string property) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(property, out JsonElement values) && values.ValueKind == JsonValueKind.Array
            ? values.EnumerateArray().Where(value => value.ValueKind == JsonValueKind.String).Select(value => value.GetString()!).ToArray()
            : [];

    private static string? ReadString(JsonElement root, string property) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    private static long? ReadLong(JsonElement root, string property) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(property, out JsonElement value) && value.TryGetInt64(out long number)
            ? number : null;

    private static void AddDetail(List<string> details, string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value)) details.Add($"{label}: {value}");
    }

    public Task<string> GenerateResponseAsync(AppCredentials credentials, string modelId, string systemInstructions,
        string prompt, bool jsonOutput = false, byte[]? imageBytes = null, CancellationToken cancellationToken = default) =>
        GenerateResponseCoreAsync(credentials, modelId, systemInstructions, prompt, jsonOutput, imageBytes, false, cancellationToken);

    public Task<string> GenerateResponseWithWebSearchAsync(AppCredentials credentials, string modelId, string systemInstructions,
        string prompt, CancellationToken cancellationToken = default) =>
        GenerateResponseCoreAsync(credentials, modelId, systemInstructions, prompt, false, null, true, cancellationToken);

    public async Task<string> GenerateResponseWithAudioAsync(AppCredentials credentials, string modelId,
        string systemInstructions, string prompt, byte[] audioBytes, string mediaType,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelId);
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        ArgumentNullException.ThrowIfNull(audioBytes);
        ArgumentException.ThrowIfNullOrWhiteSpace(mediaType);
        if (audioBytes.Length == 0) throw new ArgumentException("Audio content cannot be empty.", nameof(audioBytes));
        if (!mediaType.Equals("audio/mpeg", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("Gemini audio analysis currently accepts MP3 files only in MusicMaker.");
        systemInstructions = CurrentAiContext.AddFreshnessInstructions(systemInstructions);
        string apiKey = AiProviderKeyStore.GetApiKey(credentials, CredentialProviderName);
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Add your Gemini API key in Tools > AI Providers & Models to analyze downloaded MP3 files.");
        var config = new GenerateContentConfig
        {
            SystemInstruction = new GenAiContent { Parts = [GenAiPart.FromText(systemInstructions)] }
        };
        GenAiContent contents = new()
        {
            Parts = [GenAiPart.FromText(prompt), GenAiPart.FromBytes(audioBytes, mediaType)]
        };
        AiTaskContext.Current?.AddInteractionMessage("System", systemInstructions);
        AiTaskContext.Current?.AddInteractionMessage("User", $"{prompt}{Environment.NewLine}[Audio attached: {mediaType}, {audioBytes.Length:N0} bytes]");
        Log.Debug("AI audio request to {Provider}/{ModelId}. System instruction characters: {SystemInstructionLength}; prompt characters: {PromptLength}; audio bytes: {AudioBytes}",
            Key, modelId, systemInstructions.Length, prompt.Length, audioBytes.Length);
        AiTaskContext.Current?.ReportProgress($"Sending audio-analysis request to {Key}/{modelId}.");
        AiTaskContext.Current?.ReportProgress($"Waiting for {Key}/{modelId} to analyze the audio.");
        using Client client = CreateGeminiClient(apiKey);
        GenerateContentResponse response = await client.Models.GenerateContentAsync(
            model: NormalizeModelId(modelId), contents: contents, config: config, cancellationToken: cancellationToken).ConfigureAwait(false);
        string responseText = string.Concat(response.Candidates?.SelectMany(candidate => candidate.Content?.Parts ?? [])
            .Select(part => part.Text).Where(text => !string.IsNullOrWhiteSpace(text)) ?? []);
        AiTaskContext.Current?.ReportProgress($"Received a {responseText.Length:N0}-character response from {Key}/{modelId}.");
        AiTaskContext.Current?.AddInteractionMessage("Assistant", responseText);
        Log.Debug("AI response from {Provider}/{ModelId}: {ResponseCharacters} characters", Key, modelId, responseText.Length);
        return responseText;
    }

    private async Task<string> GenerateResponseCoreAsync(AppCredentials credentials, string modelId, string systemInstructions,
        string prompt, bool jsonOutput, byte[]? imageBytes, bool webSearch, CancellationToken cancellationToken)
    {
        systemInstructions = CurrentAiContext.AddFreshnessInstructions(systemInstructions);
        string apiKey = AiProviderKeyStore.GetApiKey(credentials, CredentialProviderName);
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Add your Gemini API key in Tools > AI Providers & Models first.");
        var config = new GenerateContentConfig
        {
            SystemInstruction = new GenAiContent { Parts = [GenAiPart.FromText(systemInstructions)] },
            Tools = webSearch ? [new GenAiTool { GoogleSearch = new GoogleSearch() }] : null
        };
        if (jsonOutput) config.ResponseMimeType = "application/json";
        GenAiContent contents = imageBytes is { Length: > 0 }
            ? new GenAiContent { Parts = [GenAiPart.FromText(prompt), GenAiPart.FromBytes(imageBytes, "image/png")] }
            : new GenAiContent { Parts = [GenAiPart.FromText(prompt)] };
        AiTaskContext.Current?.AddInteractionMessage("System", systemInstructions);
        AiTaskContext.Current?.AddInteractionMessage("User", imageBytes is { Length: > 0 }
            ? $"{prompt}{Environment.NewLine}[Image attached: {imageBytes.Length:N0} bytes]" : prompt);
        Log.Debug("AI request to {Provider}/{ModelId}. System instruction characters: {SystemInstructionLength}; prompt characters: {PromptLength}; image attached: {ImageAttached}; web search: {WebSearch}",
            Key, modelId, systemInstructions.Length, prompt.Length, imageBytes is { Length: > 0 }, webSearch);
        AiTaskContext.Current?.ReportProgress($"Sending request to {Key}/{modelId}{(webSearch ? " with web search" : string.Empty)}.");
        AiTaskContext.Current?.ReportProgress($"Waiting for {Key}/{modelId} to respond.");
        using Client client = CreateGeminiClient(apiKey);
        GenerateContentResponse response = await client.Models.GenerateContentAsync(
            model: NormalizeModelId(modelId), contents: contents, config: config, cancellationToken: cancellationToken).ConfigureAwait(false);
        string responseText = string.Concat(response.Candidates?.SelectMany(candidate => candidate.Content?.Parts ?? [])
            .Select(part => part.Text).Where(text => !string.IsNullOrWhiteSpace(text)) ?? []);
        AiTaskContext.Current?.ReportProgress($"Received a {responseText.Length:N0}-character response from {Key}/{modelId}.");
        AiTaskContext.Current?.AddInteractionMessage("Assistant", responseText);
        Log.Debug("AI response from {Provider}/{ModelId}: {ResponseCharacters} characters", Key, modelId, responseText.Length);
        return responseText;
    }

    public async Task<byte[]> GenerateImageAsync(AppCredentials credentials, string modelId, string prompt,
        string aspectRatio, CancellationToken cancellationToken = default, byte[]? referenceImageBytes = null)
    {
        string apiKey = AiProviderKeyStore.GetApiKey(credentials, "Imagen");
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Add your Gemini API key in Tools > AI Providers & Models first.");
        GenAiContent contents = referenceImageBytes is { Length: > 0 }
            ? new GenAiContent { Parts = [GenAiPart.FromText(prompt), GenAiPart.FromBytes(referenceImageBytes, "image/png")] }
            : new GenAiContent { Parts = [GenAiPart.FromText(prompt)] };
        AiTaskContext.Current?.AddInteractionMessage("User", $"Image request to {Key}/{modelId}: {prompt}{Environment.NewLine}Aspect ratio: {aspectRatio}; reference image bytes: {referenceImageBytes?.Length ?? 0:N0}");
        Log.Debug("AI image request to {Provider}/{ModelId}; prompt characters {PromptLength}; aspect ratio {AspectRatio}; reference image bytes {ImageBytes}",
            Key, modelId, prompt.Length, aspectRatio, referenceImageBytes?.Length ?? 0);
        AiTaskContext.Current?.ReportProgress($"Sending image-generation request to {Key}/{modelId}.");
        AiTaskContext.Current?.ReportProgress($"Waiting for {Key}/{modelId} to generate the image.");
        using Client client = CreateGeminiClient(apiKey);
        GenerateContentResponse response = await client.Models.GenerateContentAsync(
            model: NormalizeModelId(modelId), contents: contents,
            config: new GenerateContentConfig
            {
                ResponseModalities = ["TEXT", "IMAGE"],
                ImageConfig = new ImageConfig { ImageSize = "4K", AspectRatio = GetSupportedAspectRatio(aspectRatio) }
            }, cancellationToken: cancellationToken).ConfigureAwait(false);
        byte[]? imageBytes = response.Candidates?.SelectMany(candidate => candidate.Content?.Parts ?? [])
            .Select(part => part.InlineData?.Data).FirstOrDefault(data => data is { Length: > 0 });
        if (imageBytes is not { Length: > 0 })
            throw new InvalidOperationException("Google did not return image data. Check model availability, API access, and image-generation quotas.");
        AiTaskContext.Current?.ReportProgress($"Image generation completed; received {imageBytes.Length:N0} bytes.");
        AiTaskContext.Current?.AddInteractionMessage("Assistant", $"Image generation completed; returned {imageBytes.Length:N0} image bytes.");
        Log.Debug("AI image response from {Provider}/{ModelId}: {ImageBytes} bytes", Key, modelId, imageBytes.Length);
        return imageBytes;
    }

    public async Task<byte[]> GenerateVideoAsync(AppCredentials credentials, string prompt, byte[]? referenceImageBytes,
        string aspectRatio, string duration, string resolution, CancellationToken cancellationToken = default,
        byte[]? referenceAudioBytes = null)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        if (referenceImageBytes is { Length: 0 }) throw new ArgumentException("A reference image cannot be empty.", nameof(referenceImageBytes));
        if (referenceAudioBytes is { Length: 0 }) throw new ArgumentException("A reference audio file cannot be empty.", nameof(referenceAudioBytes));
        if (aspectRatio is not ("16:9" or "9:16")) throw new ArgumentOutOfRangeException(nameof(aspectRatio), "Gemini Omni video supports 16:9 and 9:16.");
        if (!int.TryParse(duration.TrimEnd('s'), NumberStyles.None, CultureInfo.InvariantCulture, out int seconds) || seconds is < 3 or > 15)
            throw new ArgumentOutOfRangeException(nameof(duration), "Video duration must be from 3 to 15 seconds.");
        if (resolution is not ("360p" or "720p" or "1080p" or "4k"))
            throw new ArgumentOutOfRangeException(nameof(resolution), "Choose 360p, 720p, 1080p, or 4k video output.");

        string apiKey = AiProviderKeyStore.GetApiKey(credentials, CredentialProviderName);
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Add a Gemini API key in Tools > AI Providers & Models to generate videos with Gemini Omni.");

        string? uploadedAudioName = null;
        try
        {
            if (referenceAudioBytes is { Length: > 0 })
                AiTaskContext.Current?.AddMessage("System", "Uploading the temporary audio reference to Gemini.");
            (string Uri, string Name)? uploadedAudio = referenceAudioBytes is { Length: > 0 }
                ? await UploadAudioReferenceAsync(apiKey, referenceAudioBytes, cancellationToken).ConfigureAwait(false)
                : null;
            var input = new List<object>();
            if (referenceImageBytes is { Length: > 0 })
                input.Add(new { type = "image", data = Convert.ToBase64String(referenceImageBytes), mime_type = "image/png" });
            if (uploadedAudio is { } audioReference)
            {
                uploadedAudioName = audioReference.Name;
                input.Add(new { type = "audio", uri = audioReference.Uri, mime_type = "audio/mpeg" });
            }
            input.Add(new { type = "text", text = prompt.Trim() });
            var requestBody = new Dictionary<string, object>
            {
                ["model"] = VideoModelId,
                ["store"] = false,
                ["input"] = input,
                ["response_format"] = new { type = "video", aspect_ratio = aspectRatio, duration = $"{seconds}s", resolution }
            };
            if (uploadedAudio is not null)
                requestBody["generation_config"] = new { video_config = new { task = "reference_to_video" } };
            AiTaskContext.Current?.AddInteractionMessage("User", $"Video request to {Key}/{VideoModelId}: {prompt}{Environment.NewLine}Aspect ratio: {aspectRatio}; duration: {duration}; resolution: {resolution}; reference image bytes: {referenceImageBytes?.Length ?? 0:N0}; reference audio bytes: {referenceAudioBytes?.Length ?? 0:N0}");
            Log.Debug("AI video request to {Provider}/{ModelId}; prompt characters {PromptLength}; aspect ratio {AspectRatio}; duration {Duration}; resolution {Resolution}; reference image bytes {ImageBytes}; reference audio bytes {AudioBytes}",
                Key, VideoModelId, prompt.Length, aspectRatio, duration, resolution, referenceImageBytes?.Length ?? 0, referenceAudioBytes?.Length ?? 0);
            using var request = new HttpRequestMessage(HttpMethod.Post, InteractionsEndpoint)
            {
                Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(requestBody))
            };
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            request.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);
            AiTaskContext.Current?.AddMessage("System", "Waiting for Gemini Omni to generate the video; this can take several minutes.");
            using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            requestTimeout.CancelAfter(VideoRequestTimeout);
            using HttpResponseMessage response = await VideoHttpClient.SendAsync(request,
                HttpCompletionOption.ResponseHeadersRead, requestTimeout.Token).ConfigureAwait(false);
            string responseBody = await response.Content.ReadAsStringAsync(requestTimeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                string detail = ReadApiError(responseBody);
                if (detail.Contains("blocked due to prohibited content guidelines", StringComparison.OrdinalIgnoreCase) ||
                    detail.Contains("safety", StringComparison.OrdinalIgnoreCase))
                {
                    string explanation = "Gemini rejected this video request under its video content-safety checks. Video and image generation use separate provider pipelines, so an image being accepted does not guarantee that its video request will be accepted. This result alone does not establish that the image contains disallowed content. MusicMaker does not configure or override Gemini's safety checks. For a benign scene, describe the visible clothing and calm action directly; the provider still makes the final decision.";
                    AiTaskContext.Current?.AddInteractionMessage("Provider response", detail);
                    throw new InvalidOperationException(explanation);
                }
                throw new HttpRequestException($"Gemini Omni video generation returned HTTP {(int)response.StatusCode}: {detail}", null, response.StatusCode);
            }

            Log.Debug("Gemini Omni video API returned HTTP {StatusCode} with {ResponseLength} response characters",
                (int)response.StatusCode, responseBody.Length);
            using JsonDocument document = JsonDocument.Parse(responseBody);
            JsonElement root = document.RootElement;
            string? status = ReadString(root, "status");
            if (string.Equals(status, "failed", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Gemini Omni could not generate the video: {ReadApiError(responseBody)}");
            if (root.TryGetProperty("steps", out JsonElement steps) && steps.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement step in steps.EnumerateArray())
                {
                    if (!string.Equals(ReadString(step, "type"), "model_output", StringComparison.OrdinalIgnoreCase) ||
                        !step.TryGetProperty("content", out JsonElement content) || content.ValueKind != JsonValueKind.Array) continue;
                    foreach (JsonElement part in content.EnumerateArray())
                        if (string.Equals(ReadString(part, "type"), "video", StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(ReadString(part, "mime_type"), "video/mp4", StringComparison.OrdinalIgnoreCase) &&
                            ReadString(part, "data") is { Length: > 0 } encoded)
                        {
                            byte[] video = Convert.FromBase64String(encoded);
                            if (video.Length > 0)
                            {
                                AiTaskContext.Current?.ReportProgress($"Video generation completed; received {video.Length:N0} MP4 bytes.");
                                AiTaskContext.Current?.AddInteractionMessage("Assistant", $"Video generation completed; returned {video.Length:N0} MP4 bytes.");
                                Log.Debug("AI video response from {Provider}/{ModelId}: {VideoBytes} bytes, interaction {InteractionId}",
                                    Key, VideoModelId, video.Length, ReadString(root, "id") ?? "unknown");
                                return video;
                            }
                        }
                }
            }
            throw new InvalidDataException($"Gemini Omni returned no completed MP4 video (interaction status: {status ?? "unknown"}). Check model access and video-generation quota.");
        }
        finally
        {
            if (uploadedAudioName is not null)
            {
                try
                {
                    await DeleteUploadedAudioAsync(apiKey, uploadedAudioName).ConfigureAwait(false);
                }
                catch (HttpRequestException exception)
                {
                    Log.Warning(exception, "Could not delete temporary Gemini video audio reference {FileName}; provider retention will expire it automatically", uploadedAudioName);
                }
                catch (TaskCanceledException exception)
                {
                    Log.Warning(exception, "Timed out deleting temporary Gemini video audio reference {FileName}; provider retention will expire it automatically", uploadedAudioName);
                }
            }
        }
    }

    private static async Task<(string Uri, string Name)> UploadAudioReferenceAsync(string apiKey, byte[] audioBytes,
        CancellationToken cancellationToken)
    {
        using var startRequest = new HttpRequestMessage(HttpMethod.Post, "https://generativelanguage.googleapis.com/upload/v1beta/files")
        {
            Content = new StringContent("{\"file\":{\"display_name\":\"MusicMaker video audio reference\"}}", Encoding.UTF8, "application/json")
        };
        startRequest.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);
        startRequest.Headers.TryAddWithoutValidation("X-Goog-Upload-Protocol", "resumable");
        startRequest.Headers.TryAddWithoutValidation("X-Goog-Upload-Command", "start");
        startRequest.Headers.TryAddWithoutValidation("X-Goog-Upload-Header-Content-Length", audioBytes.Length.ToString(CultureInfo.InvariantCulture));
        startRequest.Headers.TryAddWithoutValidation("X-Goog-Upload-Header-Content-Type", "audio/mpeg");
        using HttpResponseMessage startResponse = await VideoHttpClient.SendAsync(startRequest, cancellationToken).ConfigureAwait(false);
        string startBody = await startResponse.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!startResponse.IsSuccessStatusCode)
            throw new HttpRequestException($"Gemini audio upload initialization returned HTTP {(int)startResponse.StatusCode}: {ReadApiError(startBody)}", null, startResponse.StatusCode);
        if (!startResponse.Headers.TryGetValues("x-goog-upload-url", out IEnumerable<string>? uploadUrls) ||
            string.IsNullOrWhiteSpace(uploadUrls.FirstOrDefault()))
            throw new InvalidDataException("Gemini did not return a resumable upload URL for the selected MP3.");

        using var uploadRequest = new HttpRequestMessage(HttpMethod.Post, uploadUrls.First())
        {
            Content = new ByteArrayContent(audioBytes)
        };
        uploadRequest.Content.Headers.ContentType = new MediaTypeHeaderValue("audio/mpeg");
        uploadRequest.Headers.TryAddWithoutValidation("X-Goog-Upload-Offset", "0");
        uploadRequest.Headers.TryAddWithoutValidation("X-Goog-Upload-Command", "upload, finalize");
        using HttpResponseMessage uploadResponse = await VideoHttpClient.SendAsync(uploadRequest, cancellationToken).ConfigureAwait(false);
        string uploadBody = await uploadResponse.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!uploadResponse.IsSuccessStatusCode)
            throw new HttpRequestException($"Gemini MP3 upload returned HTTP {(int)uploadResponse.StatusCode}: {ReadApiError(uploadBody)}", null, uploadResponse.StatusCode);
        using JsonDocument document = JsonDocument.Parse(uploadBody);
        if (!document.RootElement.TryGetProperty("file", out JsonElement file) ||
            ReadString(file, "uri") is not { Length: > 0 } uri || ReadString(file, "name") is not { Length: > 0 } name)
            throw new InvalidDataException("Gemini did not return a usable uploaded-file URI for the MP3 reference.");
        return (uri, name);
    }

    private static async Task DeleteUploadedAudioAsync(string apiKey, string fileName)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var request = new HttpRequestMessage(HttpMethod.Delete,
            $"https://generativelanguage.googleapis.com/v1beta/{fileName}");
        request.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);
        using HttpResponseMessage response = await VideoHttpClient.SendAsync(request, timeout.Token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            string detail = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
            Log.Warning("Gemini did not delete temporary video audio reference {FileName} (HTTP {StatusCode}): {Detail}",
                fileName, (int)response.StatusCode, ReadApiError(detail));
        }
    }

    private static string ReadApiError(string responseBody)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(responseBody);
            JsonElement root = document.RootElement;
            if (root.TryGetProperty("error", out JsonElement error) && error.ValueKind == JsonValueKind.Object &&
                ReadString(error, "message") is { Length: > 0 } message) return message;
        }
        catch (JsonException) { }
        return "The provider did not return a readable error message.";
    }

    private static string GetSupportedAspectRatio(string aspectRatio)
    {
        string[] supported = ["1:1", "2:3", "3:2", "3:4", "4:3", "9:16", "16:9", "21:9"];
        if (supported.Contains(aspectRatio, StringComparer.Ordinal)) return aspectRatio;
        string[] parts = aspectRatio.Split(':', StringSplitOptions.TrimEntries);
        if (parts.Length != 2 || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double width) ||
            !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double height) || width <= 0 || height <= 0)
            throw new ArgumentException("Aspect ratio must be expressed as positive width:height values.", nameof(aspectRatio));
        double target = width / height;
        return supported.MinBy(value =>
        {
            string[] dimensions = value.Split(':');
            double ratio = double.Parse(dimensions[0], CultureInfo.InvariantCulture) /
                double.Parse(dimensions[1], CultureInfo.InvariantCulture);
            return Math.Abs(Math.Log(ratio / target));
        })!;
    }

    public IChatClient CreateChatClient(AppCredentials credentials, string modelId)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelId);
        string apiKey = AiProviderKeyStore.GetApiKey(credentials, CredentialProviderName);
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Add your Gemini API key in Tools > AI Providers & Models first.");
        return CreateGeminiClient(apiKey).AsIChatClient(NormalizeModelId(modelId));
    }
}
