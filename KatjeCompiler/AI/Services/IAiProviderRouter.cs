namespace KatjeCompiler.AI.Services;

public interface IAiProviderRouter
{
    Task<GeneratedPostContent> GeneratePostAndImagePromptAsync(string topic, string tone, AiTextProvider textProvider,
        CancellationToken cancellationToken = default);

    Task<GeneratedPostContent> GeneratePostAndImagePromptAsync(PostGenerationOptions options, AiTaskContext? taskContext = null,
        CancellationToken cancellationToken = default);

    Task<GeneratedPostContent> GenerateImagePostContentAsync(PostGenerationOptions options, byte[] originImagePng,
        AiTaskContext? taskContext = null, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> SuggestPageTopicsAsync(string pageName, string pageId, string pageConcept,
        IReadOnlyList<string> existingTopics, IReadOnlyList<string> existingPosts, AiTextProvider textProvider,
        AiTaskContext? taskContext = null, CancellationToken cancellationToken = default);

    Task<string> RewritePageConceptAsync(string pageName, string existingConcept, IReadOnlyList<string> existingPosts,
        AiTextProvider textProvider, AiTaskContext? taskContext = null, CancellationToken cancellationToken = default);

    Task<string> DefineWritingStyleAsync(string styleName, string existingDefinition, AiTextProvider textProvider,
        AiTaskContext? taskContext = null, CancellationToken cancellationToken = default);

    Task<string> DefinePostToneAsync(string toneName, string existingDefinition, AiTextProvider textProvider,
        AiTaskContext? taskContext = null, CancellationToken cancellationToken = default);

    Task<string> GenerateImagePromptFromCaptionAsync(string caption, AiTextProvider textProvider,
        AiTaskContext? taskContext = null, CancellationToken cancellationToken = default, string basicImageConcept = "");

    Task<RssArticlePostSuggestions> SuggestRssArticlePostAsync(AiArticle article, string articleContext,
        byte[]? articleReferenceImage, AiTextProvider textProvider,
        AiTaskContext? taskContext = null, CancellationToken cancellationToken = default);

    Task<string> SuggestRssArticleInstructionsAsync(AiArticle article, bool forImage, string currentInstructions,
        string articleContext, byte[]? articleReferenceImage, AiTextProvider textProvider,
        AiTaskContext? taskContext = null, CancellationToken cancellationToken = default);

    Task<byte[]> GenerateImageBytesAsync(string imagePrompt, AiImageProvider imageProvider,
        CancellationToken cancellationToken = default, string aspectRatio = "3:2", string basicImageConcept = "",
        byte[]? referenceImageBytes = null, string imageStyle = "", bool referenceImageIsStyleReference = false);

    Task<string> DefineImageStyleAsync(string styleName, string existingDefinition, AiTextProvider textProvider,
        AiTaskContext? taskContext = null, CancellationToken cancellationToken = default);
}
