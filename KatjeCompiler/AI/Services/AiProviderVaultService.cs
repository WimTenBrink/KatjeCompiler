namespace KatjeCompiler.AI.Services;

public sealed class AiProviderVaultService : IAiProviderSettingsStore
{
    private const int MinimumPasswordLength = 8;
    private const int Pbkdf2Iterations = 600_000;
    private const string EncryptedExportMarker = "Katje.AiProviderVault.Encrypted.v1";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly byte[] DpapiEntropy = SHA256.HashData(Encoding.UTF8.GetBytes("Katje.Providers.AiProviderVault.v1"));
    private readonly string _vaultPath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public AiProviderVaultService(string? storageDirectory = null)
    {
        string applicationData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string root = storageDirectory ?? Path.Combine(applicationData, "Katje", "KatjeCompiler");
        string userName = string.Concat(Environment.UserName.Select(character =>
            Path.GetInvalidFileNameChars().Contains(character) ? '_' : character));
        _vaultPath = Path.Combine(root, $"providers-{userName}.vault");
        if (storageDirectory is null && !File.Exists(_vaultPath))
        {
            string legacyRoot = Path.Combine(applicationData, "Katje", "Providers");
            string legacyVaultPath = Path.Combine(legacyRoot, $"providers-{userName}.vault");
            if (File.Exists(legacyVaultPath))
            {
                Directory.CreateDirectory(root);
                try
                {
                    File.Copy(legacyVaultPath, _vaultPath);
                    Log.Information("Copied the current user's encrypted AI provider vault into KatjeCompiler settings from {LegacyVaultPath} to {VaultPath}", legacyVaultPath, _vaultPath);
                }
                catch (IOException) when (File.Exists(_vaultPath))
                {
                }
            }
        }
    }

    public string VaultPath => _vaultPath;

    public AiProviderVaultDocument LoadDocument()
    {
        _gate.Wait();
        try
        {
            return ReadDocument();
        }
        finally
        {
            _gate.Release();
        }
    }

    public IAiProviderSettings Load() => CreateSettings(LoadDocument());

    public void Save(IAiProviderSettings settings) =>
        throw new NotSupportedException("AI provider settings are read-only in consuming applications. Use the Providers manager to edit them.");

    public void SaveDefaults(IAiProviderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _gate.Wait();
        try
        {
            AiProviderVaultDocument document = ReadDocument();
            document.DefaultProviders = new(settings.DefaultProviders, StringComparer.OrdinalIgnoreCase);
            document.DefaultTextModels = new(settings.DefaultTextModels, StringComparer.OrdinalIgnoreCase);
            document.DefaultVisionModels = new(settings.DefaultVisionModels, StringComparer.OrdinalIgnoreCase);
            document.DefaultImageModels = new(settings.DefaultImageModels, StringComparer.OrdinalIgnoreCase);
            Validate(document);
            WriteDocument(document);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void SaveDocument(AiProviderVaultDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        Validate(document);
        _gate.Wait();
        try
        {
            WriteDocument(document);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Export(string filePath, string? password = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        AiProviderVaultDocument document = LoadDocument();
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(document, JsonOptions);
        try
        {
            byte[] output = string.IsNullOrEmpty(password) ? json.ToArray() : EncryptExport(json, password);
            try
            {
                File.WriteAllBytes(Path.GetFullPath(filePath), output);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(output);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(json);
            ClearSecrets(document);
        }
    }

    public int ImportFacePageVault(string? filePath = null)
    {
        string legacyPath = filePath ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FbPageManager", "vault.dat");
        if (!File.Exists(legacyPath)) throw new FileNotFoundException("The original FacePage vault was not found.", legacyPath);
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("The FacePage vault uses Windows DPAPI CurrentUser protection.");

        byte[] encrypted = File.ReadAllBytes(legacyPath);
        byte[]? plaintext = null;
        LegacyFacePageSettings legacy;
        try
        {
            plaintext = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
            legacy = JsonSerializer.Deserialize<LegacyFacePageSettings>(plaintext,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? throw new InvalidDataException("The FacePage vault did not contain valid settings.");
        }
        catch (CryptographicException exception)
        {
            throw new InvalidDataException("The FacePage vault cannot be opened by this Windows user.", exception);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(encrypted);
            if (plaintext is not null) CryptographicOperations.ZeroMemory(plaintext);
        }

        AiProviderVaultDocument document = LoadDocument();
        int importedKeys = 0;
        foreach ((string providerName, Dictionary<string, string> keys) in legacy.ProviderApiKeys)
        {
            string providerId = NormalizeProviderId(providerName);
            EnsureProvider(document, providerId);
            foreach ((string keyName, string value) in keys)
            {
                if (string.IsNullOrWhiteSpace(keyName) || string.IsNullOrWhiteSpace(value)) continue;
                UpsertKey(document, providerId, keyName, value);
                importedKeys++;
            }
        }
        ImportLegacyKey(document, "ChatGPT", "FacePage OpenAI key", legacy.OpenAiApiKey, ref importedKeys);
        ImportLegacyKey(document, "Gemini", "FacePage Gemini key", legacy.GeminiApiKey, ref importedKeys);
        ImportLegacyKey(document, "Groq", "FacePage Groq key", legacy.GroqApiKey, ref importedKeys);

        foreach ((string providerName, string selectedKey) in legacy.SelectedProviderApiKeys)
        {
            string providerId = NormalizeProviderId(providerName);
            if (document.Keys.Any(key => string.Equals(key.ProviderId, providerId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(key.Name, selectedKey, StringComparison.OrdinalIgnoreCase)))
                document.SelectedKeys[providerId] = selectedKey;
        }
        ImportLegacyModels(document, legacy.DefaultTextModels, AiModelCapability.TextGeneration);
        ImportLegacyModels(document, legacy.DefaultVisionModels, AiModelCapability.TextGeneration | AiModelCapability.ImageInput);
        ImportLegacyModels(document, legacy.DefaultImageModels, AiModelCapability.ImageGeneration);
        SaveDocument(document);
        ClearSecrets(document);
        legacy.ClearSecrets();

        string inventoryPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AIProviders.json");
        if (File.Exists(inventoryPath)) Import(inventoryPath);
        return importedKeys;
    }

    public void Import(string filePath, string? password = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        byte[] input = File.ReadAllBytes(Path.GetFullPath(filePath));
        byte[]? plaintext = null;
        try
        {
            if (IsProviderInventory(input))
            {
                ImportProviderInventory(input);
                return;
            }
            plaintext = IsEncryptedExport(input) ? DecryptExport(input, password) : input.ToArray();
            AiProviderVaultDocument document = JsonSerializer.Deserialize<AiProviderVaultDocument>(plaintext)
                ?? throw new InvalidDataException("The selected file does not contain a provider vault.");
            Validate(document);
            SaveDocument(document);
            ClearSecrets(document);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(input);
            if (plaintext is not null) CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private AiProviderVaultDocument ReadDocument()
    {
        if (!File.Exists(_vaultPath))
        {
            AiProviderVaultDocument initial = CreateInitialDocument();
            WriteDocument(initial);
            return initial;
        }

        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("The provider vault requires Windows DPAPI CurrentUser protection.");
        byte[] protectedBytes = File.ReadAllBytes(_vaultPath);
        byte[]? plaintext = null;
        try
        {
            plaintext = ProtectedData.Unprotect(protectedBytes, DpapiEntropy, DataProtectionScope.CurrentUser);
            AiProviderVaultDocument document = JsonSerializer.Deserialize<AiProviderVaultDocument>(plaintext)
                ?? throw new InvalidDataException("The AI provider vault is empty or invalid.");
            using JsonDocument rawDocument = JsonDocument.Parse(plaintext);
            if (rawDocument.RootElement.TryGetProperty("Models", out JsonElement models) && models.ValueKind == JsonValueKind.Array)
            {
                DateTimeOffset legacyAddedUtc = new(File.GetLastWriteTimeUtc(_vaultPath), TimeSpan.Zero);
                JsonElement[] storedModels = models.EnumerateArray().ToArray();
                for (int index = 0; index < Math.Min(storedModels.Length, document.Models.Count); index++)
                {
                    JsonElement storedModel = storedModels[index];
                    if (!storedModel.TryGetProperty("AddedUtc", out _) && !storedModel.TryGetProperty("addedUtc", out _))
                        document.Models[index].AddedUtc = legacyAddedUtc;
                }
                if (storedModels.Any(model => !model.TryGetProperty("AddedUtc", out _) && !model.TryGetProperty("addedUtc", out _)))
                    WriteDocument(document);
            }
            return document;
        }
        catch (CryptographicException exception)
        {
            throw new InvalidDataException("The AI provider vault cannot be opened by this Windows user. Restore the original profile or import a provider-vault export.", exception);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(protectedBytes);
            if (plaintext is not null) CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private void WriteDocument(AiProviderVaultDocument document)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("The provider vault requires Windows DPAPI CurrentUser protection.");
        string? directory = Path.GetDirectoryName(_vaultPath);
        if (directory is null) throw new InvalidOperationException("The provider vault path has no parent directory.");
        Directory.CreateDirectory(directory);
        byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(document, JsonOptions);
        byte[]? protectedBytes = null;
        string temporaryPath = _vaultPath + ".tmp";
        try
        {
            protectedBytes = ProtectedData.Protect(plaintext, DpapiEntropy, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(temporaryPath, protectedBytes);
            File.Move(temporaryPath, _vaultPath, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
            if (protectedBytes is not null) CryptographicOperations.ZeroMemory(protectedBytes);
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    private void ImportProviderInventory(ReadOnlySpan<byte> inventoryBytes)
    {
        using JsonDocument inventory = JsonDocument.Parse(inventoryBytes.ToArray());
        if (!inventory.RootElement.TryGetProperty("providers", out JsonElement providerArray) || providerArray.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("The provider inventory does not contain a providers array.");
        AiProviderVaultDocument document = LoadDocument();
        foreach (JsonElement sourceProvider in providerArray.EnumerateArray())
        {
            string? providerId = ReadString(sourceProvider, "name");
            if (string.IsNullOrWhiteSpace(providerId)) continue;
            string endpoint = ReadString(sourceProvider, "endpointUrl") ?? string.Empty;
            AiProviderVaultProvider? provider = document.Providers.FirstOrDefault(item =>
                string.Equals(item.Id, providerId, StringComparison.OrdinalIgnoreCase));
            if (provider is null)
            {
                provider = new AiProviderVaultProvider
                {
                    Id = providerId,
                    Name = providerId,
                    AuthenticationMode = GetDefaultAuthenticationMode(providerId)
                };
                document.Providers.Add(provider);
            }
            if (!string.IsNullOrWhiteSpace(endpoint)) provider.Endpoint = endpoint;

            if (sourceProvider.TryGetProperty("models", out JsonElement models) && models.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement sourceModel in models.EnumerateArray())
                {
                    string? modelId = sourceModel.ValueKind == JsonValueKind.String ? sourceModel.GetString() : ReadString(sourceModel, "id");
                    if (string.IsNullOrWhiteSpace(modelId)) continue;
                    if (!document.Models.Any(model => string.Equals(model.ProviderId, providerId, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(model.Id, modelId, StringComparison.OrdinalIgnoreCase)))
                    {
                        document.Models.Add(new AiProviderVaultModel
                        {
                            ProviderId = providerId,
                            Id = modelId,
                            DisplayName = modelId,
                            Details = "Imported model ID from the current-user AI provider inventory.",
                            Capabilities = InferCapabilities(modelId)
                        });
                    }
                }
            }

            if (!sourceProvider.TryGetProperty("keys", out JsonElement keys) || keys.ValueKind != JsonValueKind.Array) continue;
            foreach (JsonElement sourceKey in keys.EnumerateArray())
            {
                string? keyName = ReadString(sourceKey, "name");
                string? encryptedValue = ReadString(sourceKey, "encryptedValue");
                if (string.IsNullOrWhiteSpace(keyName) || string.IsNullOrWhiteSpace(encryptedValue)) continue;
                string prefix = "dpapi-currentuser:";
                if (!encryptedValue.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"The inventory key named '{keyName}' for {providerId} is not encrypted with Windows DPAPI CurrentUser.");
                if (!OperatingSystem.IsWindows())
                    throw new PlatformNotSupportedException("The provider inventory uses Windows DPAPI CurrentUser encryption.");
                byte[] cipher = Convert.FromBase64String(encryptedValue[prefix.Length..]);
                byte[] clear = ProtectedData.Unprotect(cipher, null, DataProtectionScope.CurrentUser);
                try
                {
                    string value = Encoding.UTF8.GetString(clear);
                    if (string.IsNullOrWhiteSpace(value)) continue;
                    AiProviderVaultKey? existing = document.Keys.FirstOrDefault(key =>
                        string.Equals(key.ProviderId, providerId, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(key.Name, keyName, StringComparison.OrdinalIgnoreCase));
                    if (existing is null)
                        document.Keys.Add(new AiProviderVaultKey { ProviderId = providerId, Name = keyName, Value = value });
                    else
                        existing.Value = value;
                    document.SelectedKeys.TryAdd(providerId, keyName);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(cipher);
                    CryptographicOperations.ZeroMemory(clear);
                }
            }
        }
        SaveDocument(document);
        ClearSecrets(document);
    }

    private static bool IsProviderInventory(ReadOnlySpan<byte> input)
    {
        using JsonDocument document = JsonDocument.Parse(input.ToArray());
        return document.RootElement.ValueKind == JsonValueKind.Object &&
            document.RootElement.TryGetProperty("providers", out JsonElement providers) && providers.ValueKind == JsonValueKind.Array;
    }

    private static string? ReadString(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    private static void ImportLegacyKey(AiProviderVaultDocument document, string providerId, string name, string value, ref int importedKeys)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        EnsureProvider(document, providerId);
        UpsertKey(document, providerId, name, value);
        importedKeys++;
    }

    private static void UpsertKey(AiProviderVaultDocument document, string providerId, string name, string value)
    {
        AiProviderVaultKey? key = document.Keys.FirstOrDefault(item =>
            string.Equals(item.ProviderId, providerId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
        if (key is null) document.Keys.Add(new AiProviderVaultKey { ProviderId = providerId, Name = name, Value = value });
        else key.Value = value;
        document.SelectedKeys.TryAdd(providerId, name);
    }

    private static string NormalizeProviderId(string providerId) => providerId.Trim().ToUpperInvariant() switch
    {
        "CHATGPT" or "OPENAI" => "OpenAI",
        "IMAGEN" or "GEMINI" => "Gemini",
        _ => providerId.Trim()
    };

    private static void EnsureProvider(AiProviderVaultDocument document, string providerId)
    {
        if (document.Providers.Any(provider => string.Equals(provider.Id, providerId, StringComparison.OrdinalIgnoreCase))) return;
        if (AiModelGroups.TryResolveRuntimeProvider(providerId, out AiProviderKey key))
        {
            IAiProviderDefinition definition = AiProviderRegistry.Get(key);
            document.Providers.Add(new AiProviderVaultProvider
            {
                Id = providerId,
                Name = providerId,
                Endpoint = definition.DefaultApiEndpoint,
                ModelsEndpoint = definition.DefaultModelsEndpoint
            });
            return;
        }
        document.Providers.Add(new AiProviderVaultProvider { Id = providerId, Name = providerId });
    }

    private static void ImportLegacyModels(AiProviderVaultDocument document, Dictionary<string, string> models, AiModelCapability capability)
    {
        foreach ((string providerName, string modelId) in models)
        {
            if (string.IsNullOrWhiteSpace(modelId)) continue;
            string providerId = NormalizeProviderId(providerName);
            EnsureProvider(document, providerId);
            AiProviderVaultModel? model = document.Models.FirstOrDefault(item =>
                string.Equals(item.ProviderId, providerId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(item.Id, modelId, StringComparison.OrdinalIgnoreCase));
            if (model is null) document.Models.Add(new AiProviderVaultModel { ProviderId = providerId, Id = modelId, DisplayName = modelId });
            else model.Capabilities |= capability;
            if (model is null) document.Models.Last().Capabilities = capability;
        }
    }

    private static AiModelCapability InferCapabilities(string modelId)
    {
        string name = modelId.ToLowerInvariant();
        if (name.Contains("embed", StringComparison.Ordinal) || name.Contains("rerank", StringComparison.Ordinal) ||
            name.Contains("whisper", StringComparison.Ordinal) || name.Contains("tts", StringComparison.Ordinal) ||
            name.Contains("audio", StringComparison.Ordinal) || name.Contains("moderation", StringComparison.Ordinal))
            return AiModelCapability.None;
        AiModelCapability capabilities = AiModelCapability.TextGeneration;
        if (name.Contains("vision", StringComparison.Ordinal) || name.Contains("-vl", StringComparison.Ordinal) ||
            name.Contains("llava", StringComparison.Ordinal) || name.Contains("4o", StringComparison.Ordinal))
            capabilities |= AiModelCapability.ImageInput;
        if (name.Contains("imagen", StringComparison.Ordinal) || name.Contains("dall-e", StringComparison.Ordinal) ||
            name.Contains("imagegen", StringComparison.Ordinal) || name.Contains("image-generation", StringComparison.Ordinal))
            return AiModelCapability.ImageGeneration;
        return capabilities;
    }

    private static AiProviderVaultDocument CreateInitialDocument() => new()
    {
        Providers = AiProviderRegistry.All.Select(definition => new AiProviderVaultProvider
        {
            Id = definition.Key.ToString(),
            Name = definition.Key.ToString(),
            Endpoint = definition.DefaultApiEndpoint,
            ModelsEndpoint = definition.DefaultModelsEndpoint,
            AuthenticationMode = GetDefaultAuthenticationMode(definition.Key.ToString())
        }).ToList()
    };

    private static string GetDefaultAuthenticationMode(string providerId) => providerId.Equals("Copilot", StringComparison.OrdinalIgnoreCase)
        ? "GitHub Copilot sign-in"
        : providerId.Equals("Ollama", StringComparison.OrdinalIgnoreCase) ? "Local / no key" : "API key";

    private static IAiProviderSettings CreateSettings(AiProviderVaultDocument document)
    {
        var settings = new AiProviderSettingsSnapshot
        {
            ProviderApiKeys = document.Keys
                .Where(key => !string.IsNullOrWhiteSpace(key.ProviderId) && !string.IsNullOrWhiteSpace(key.Name))
                .GroupBy(key => key.ProviderId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key,
                    group => group.GroupBy(key => key.Name, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(keys => keys.Key, keys => keys.Last().Value, StringComparer.OrdinalIgnoreCase),
                    StringComparer.OrdinalIgnoreCase),
            SelectedProviderApiKeys = new(document.SelectedKeys, StringComparer.OrdinalIgnoreCase),
            DefaultTextModels = new(document.DefaultTextModels ?? new(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase),
            DefaultVisionModels = new(document.DefaultVisionModels ?? new(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase),
            DefaultImageModels = new(document.DefaultImageModels ?? new(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase),
            DefaultProviders = new(document.DefaultProviders ?? new(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase)
        };
        settings.OpenAiApiKey = GetSelectedKey(settings, nameof(AiProviderKey.OpenAI));
        settings.GeminiApiKey = GetSelectedKey(settings, nameof(AiProviderKey.Gemini));
        settings.GroqApiKey = GetSelectedKey(settings, nameof(AiProviderKey.Groq));
        return settings;
    }

    private static string GetSelectedKey(AiProviderSettingsSnapshot settings, string providerId)
    {
        if (!settings.ProviderApiKeys.TryGetValue(providerId, out Dictionary<string, string>? keys)) return string.Empty;
        string? selected = settings.SelectedProviderApiKeys.GetValueOrDefault(providerId);
        return selected is not null && keys.TryGetValue(selected, out string? value)
            ? value
            : keys.Values.FirstOrDefault() ?? string.Empty;
    }

    private static void Validate(AiProviderVaultDocument document)
    {
        if (document.SchemaVersion != 1) throw new InvalidDataException($"Unsupported provider vault schema version {document.SchemaVersion}.");
        if (document.Providers.Any(provider => string.IsNullOrWhiteSpace(provider.Id) || string.IsNullOrWhiteSpace(provider.Name)))
            throw new InvalidDataException("Every provider must have an ID and a name.");
        if (document.Models.Any(model => string.IsNullOrWhiteSpace(model.ProviderId) || string.IsNullOrWhiteSpace(model.Id)))
            throw new InvalidDataException("Every model must have a provider ID and model ID.");
        if (document.Keys.Any(key => string.IsNullOrWhiteSpace(key.ProviderId) || string.IsNullOrWhiteSpace(key.Name)))
            throw new InvalidDataException("Every key must have a provider ID and a name.");
        if (document.TaskDefaults.Any(pair => string.IsNullOrWhiteSpace(pair.Key) ||
            string.IsNullOrWhiteSpace(pair.Value.ProviderId) || string.IsNullOrWhiteSpace(pair.Value.ModelId)))
            throw new InvalidDataException("Every AI task default must have a usage name, provider ID, and model ID.");
        EnsureUnique(document.Providers.Select(provider => provider.Id), "provider ID");
        EnsureUnique(document.Models.Select(model => $"{model.ProviderId}\0{model.Id}"), "provider/model ID");
        EnsureUnique(document.Keys.Select(key => $"{key.ProviderId}\0{key.Name}"), "provider/key name");
    }

    private static void EnsureUnique(IEnumerable<string> values, string description)
    {
        if (values.GroupBy(value => value, StringComparer.OrdinalIgnoreCase).Any(group => group.Count() > 1))
            throw new InvalidDataException($"The provider vault contains a duplicate {description}.");
    }

    private static byte[] EncryptExport(ReadOnlySpan<byte> plaintext, string password)
    {
        ValidatePassword(password);
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] nonce = RandomNumberGenerator.GetBytes(12);
        byte[] key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Pbkdf2Iterations, HashAlgorithmName.SHA256, 32);
        byte[] ciphertext = new byte[plaintext.Length];
        byte[] tag = new byte[16];
        try
        {
            using var aes = new AesGcm(key, tag.Length);
            aes.Encrypt(nonce, plaintext, ciphertext, tag, Encoding.UTF8.GetBytes(EncryptedExportMarker));
            return JsonSerializer.SerializeToUtf8Bytes(new EncryptedExportEnvelope
            {
                Format = EncryptedExportMarker,
                Iterations = Pbkdf2Iterations,
                Salt = Convert.ToBase64String(salt),
                Nonce = Convert.ToBase64String(nonce),
                Tag = Convert.ToBase64String(tag),
                Ciphertext = Convert.ToBase64String(ciphertext)
            }, JsonOptions);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(ciphertext);
            CryptographicOperations.ZeroMemory(tag);
        }
    }

    private static byte[] DecryptExport(ReadOnlySpan<byte> input, string? password)
    {
        if (string.IsNullOrEmpty(password)) throw new InvalidDataException("This export is encrypted; provide its password to import it.");
        ValidatePassword(password);
        EncryptedExportEnvelope envelope = JsonSerializer.Deserialize<EncryptedExportEnvelope>(input)
            ?? throw new InvalidDataException("The encrypted provider export is invalid.");
        if (!string.Equals(envelope.Format, EncryptedExportMarker, StringComparison.Ordinal) ||
            envelope.Iterations is < 100_000 or > 2_000_000)
            throw new InvalidDataException("The encrypted provider export has unsupported encryption settings.");
        byte[] salt = Convert.FromBase64String(envelope.Salt);
        byte[] nonce = Convert.FromBase64String(envelope.Nonce);
        byte[] tag = Convert.FromBase64String(envelope.Tag);
        byte[] ciphertext = Convert.FromBase64String(envelope.Ciphertext);
        byte[] key = Rfc2898DeriveBytes.Pbkdf2(password, salt, envelope.Iterations, HashAlgorithmName.SHA256, 32);
        byte[] plaintext = new byte[ciphertext.Length];
        try
        {
            using var aes = new AesGcm(key, tag.Length);
            aes.Decrypt(nonce, ciphertext, tag, plaintext, Encoding.UTF8.GetBytes(EncryptedExportMarker));
            return plaintext;
        }
        catch
        {
            CryptographicOperations.ZeroMemory(plaintext);
            throw;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(ciphertext);
            CryptographicOperations.ZeroMemory(tag);
        }
    }

    private static bool IsEncryptedExport(ReadOnlySpan<byte> input)
    {
        using JsonDocument document = JsonDocument.Parse(input.ToArray());
        return document.RootElement.TryGetProperty("format", out JsonElement format) &&
            string.Equals(format.GetString(), EncryptedExportMarker, StringComparison.Ordinal);
    }

    private static void ValidatePassword(string password)
    {
        if (password.Length < MinimumPasswordLength)
            throw new ArgumentException("Export passwords must contain at least eight characters.", nameof(password));
    }

    private static void ClearSecrets(AiProviderVaultDocument document)
    {
        foreach (AiProviderVaultKey key in document.Keys) key.Value = string.Empty;
    }

    private sealed class LegacyFacePageSettings
    {
        public string OpenAiApiKey { get; set; } = string.Empty;
        public string GeminiApiKey { get; set; } = string.Empty;
        public string GroqApiKey { get; set; } = string.Empty;
        public Dictionary<string, Dictionary<string, string>> ProviderApiKeys { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> SelectedProviderApiKeys { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> DefaultTextModels { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> DefaultVisionModels { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> DefaultImageModels { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        public void ClearSecrets()
        {
            OpenAiApiKey = string.Empty;
            GeminiApiKey = string.Empty;
            GroqApiKey = string.Empty;
            foreach (Dictionary<string, string> keys in ProviderApiKeys.Values)
                foreach (string name in keys.Keys.ToArray()) keys[name] = string.Empty;
        }
    }

    private sealed class AiProviderSettingsSnapshot : IAiProviderSettings
    {
        public string OpenAiApiKey { get; set; } = string.Empty;
        public string GeminiApiKey { get; set; } = string.Empty;
        public string GroqApiKey { get; set; } = string.Empty;
        public Dictionary<string, Dictionary<string, string>> ProviderApiKeys { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> SelectedProviderApiKeys { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> DefaultTextModels { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> DefaultVisionModels { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> DefaultImageModels { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> DefaultProviders { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class EncryptedExportEnvelope
    {
        public string Format { get; set; } = string.Empty;
        public int Iterations { get; set; }
        public string Salt { get; set; } = string.Empty;
        public string Nonce { get; set; } = string.Empty;
        public string Tag { get; set; } = string.Empty;
        public string Ciphertext { get; set; } = string.Empty;
    }
}
