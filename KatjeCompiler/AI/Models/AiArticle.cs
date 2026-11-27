namespace KatjeCompiler.AI.Models;

public sealed record AiArticle(
    string FeedName,
    string Title,
    string Summary,
    string Url,
    DateTimeOffset? PublishedUtc,
    string Content = "",
    string Author = "",
    IReadOnlyList<string>? Categories = null,
    IReadOnlyList<string>? ImageUrls = null,
    DateTimeOffset? UpdatedUtc = null,
    string FeedDetails = "");

public sealed record RssArticlePostSuggestions(string EnglishTopic, string PostInstructions, string ImageInstructions);
