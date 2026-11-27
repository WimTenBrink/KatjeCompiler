namespace KatjeCompiler.AI.Models;

public enum AiTaskStatus
{
    Queued,
    Running,
    Succeeded,
    Failed,
    Cancelled
}

public sealed record AiTaskMessage(DateTimeOffset Timestamp, string Role, string Content);

public sealed record AiTaskPlanStep(string Name, string Purpose, Func<AiTaskContext, Task> Work);

public sealed class AiTaskRecord
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; init; } = string.Empty;
    public string Purpose { get; init; } = string.Empty;
    public string? CurrentAction { get; internal set; }
    public Guid? ParentTaskId { get; init; }
    public string? ParentTaskName { get; init; }
    internal Guid? RootTaskId { get; init; }
    internal int Depth { get; init; }
    public AiTaskStatus Status { get; internal set; } = AiTaskStatus.Queued;
    public string? Error { get; internal set; }
    public string Engine { get; internal set; } = string.Empty;
    public string Model { get; internal set; } = string.Empty;
    public string KeyName { get; internal set; } = string.Empty;
    public DateTimeOffset CreatedUtc { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedUtc { get; internal set; }
    public List<AiTaskMessage> Messages { get; } = [];
    internal Func<AiTaskContext, Task<object?>>? Work { get; init; }
    internal TaskCompletionSource<object?>? Completion { get; init; }
    internal CancellationTokenSource Cancellation { get; } = new();
    internal CancellationTokenRegistration CallerCancellation { get; set; }
}

public sealed class AiQuestionField
{
    public string Label { get; init; } = string.Empty;
    public string Kind { get; init; } = "text";
    public string Group { get; init; } = string.Empty;
    public string[] Options { get; init; } = [];
}

public sealed class AiUserQuestion
{
    public string Question { get; init; } = string.Empty;
    public IReadOnlyList<AiQuestionField> Fields { get; init; } = [];
}

public sealed class AiUserAnswer
{
    public Dictionary<string, string> Values { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public bool LetAiDecide { get; init; }
}

public sealed record PostGenerationOptions(
    string PageName,
    string Topic,
    string Tone,
    string Length,
    string WritingStyle,
    string AdditionalInstructions,
    AiTextProvider TextProvider,
    string EditableCaption = "",
    string PageConcept = "",
    string BasicImageConcept = "",
    bool StoryWritingMode = false,
    string ArticleContext = "",
    byte[]? ArticleReferenceImage = null,
    AiArticle? SourceArticle = null);
