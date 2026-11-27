namespace KatjeCompiler.AI.Services.Providers;

public sealed class OllamaProviderDefinition() : OpenAiCompatibleProviderDefinition(
    AiProviderKey.Ollama, "Ollama", "http://localhost:11434/v1", isAnonymousLocalProvider: true)
{
    public override async Task<AiProviderCatalogEntry> GetModelsAsync(HttpClient httpClient,
        AppCredentials credentials, CancellationToken cancellationToken = default)
    {
        try
        {
            using HttpResponseMessage response = await httpClient.GetAsync("http://localhost:11434/api/tags", cancellationToken)
                .ConfigureAwait(false);
            string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"Ollama returned HTTP {(int)response.StatusCode} while listing local models.", null, response.StatusCode);
            using JsonDocument document = JsonDocument.Parse(body);
            if (!TryGetArray(document.RootElement, "models", out JsonElement array))
                throw new InvalidDataException("Ollama returned a model-list response without a models array.");
            var models = new List<AiProviderModel>();
            if (TryGetArray(document.RootElement, "models", out array))
            {
                foreach (JsonElement item in array.EnumerateArray())
                {
                    string? id = ReadString(item, "model") ?? ReadString(item, "name");
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    string normalized = id.ToLowerInvariant();
                    AiModelCapability capabilities = normalized.Contains("embed", StringComparison.Ordinal)
                        ? AiModelCapability.None : AiModelCapability.TextGeneration;
                    if (normalized.Contains("vision", StringComparison.Ordinal) || normalized.Contains("llava", StringComparison.Ordinal) ||
                        normalized.Contains("qwen2.5vl", StringComparison.Ordinal) || normalized.Contains("qwen3-vl", StringComparison.Ordinal))
                        capabilities |= AiModelCapability.ImageInput;
                    string details = item.TryGetProperty("details", out JsonElement detailsElement)
                        ? string.Join(" | ", new[]
                        {
                            ReadString(detailsElement, "family") is { } family ? $"Family: {family}" : null,
                            ReadString(detailsElement, "parameter_size") is { } size ? $"Parameters: {size}" : null,
                            ReadString(detailsElement, "quantization_level") is { } quantization ? $"Quantization: {quantization}" : null
                        }.Where(value => value is not null)!)
                        : "Local Ollama model.";
                    long? created = item.TryGetProperty("modified_at", out JsonElement modified) &&
                        DateTimeOffset.TryParse(modified.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset date)
                            ? date.ToUnixTimeSeconds() : null;
                    models.Add(new AiProviderModel(Key, id, id, string.IsNullOrWhiteSpace(details) ? "Local Ollama model." : details,
                        capabilities, created));
                }
            }
            return new AiProviderCatalogEntry(Key, models.OrderByDescending(model => model.CreatedUtc ?? 0)
                .ThenBy(model => model.Id, StringComparer.OrdinalIgnoreCase).ToArray());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            Log.Warning(exception, "Unable to load available models from {Provider}", Key);
            return new AiProviderCatalogEntry(Key, [], exception.Message);
        }
    }
}
