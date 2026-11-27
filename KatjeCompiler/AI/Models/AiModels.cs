namespace KatjeCompiler.AI.Models;

public enum AiTextProvider
{
    ChatGPT,
    Gemini,
    Groq,
    DeepSeek,
    Mistral,
    Perplexity,
    Ollama,
    HuggingFace,
    OpenRouter,
    Anthropic,
    Cohere,
    Copilot
}

public enum AiImageProvider
{
    OpenAIImage,
    GoogleImage
}

public enum AiVideoProvider
{
    GoogleGeminiOmni
}

public sealed record GeneratedPostContent(
    [property: JsonPropertyName("caption")] string Caption,
    [property: JsonPropertyName("imagePrompt")] string ImagePrompt,
    [property: JsonPropertyName("clarifyingQuestion")] string? ClarifyingQuestion = null,
    [property: JsonPropertyName("feeling")] string Feeling = "",
    [property: JsonPropertyName("suggestedTopic")] string SuggestedTopic = "");
