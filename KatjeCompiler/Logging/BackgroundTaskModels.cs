namespace KatjeCompiler.Logging;

public enum BackgroundTaskStatus
{
    Waiting,
    Running,
    Completed,
    Failed,
    Cancelled
}

public sealed record BackgroundTaskActivity(DateTimeOffset Timestamp, string Action, string Details);

public sealed record BackgroundTaskSnapshot(
    Guid Id,
    string Name,
    string Purpose,
    string Category,
    BackgroundTaskStatus Status,
    DateTimeOffset CreatedUtc,
    DateTimeOffset? StartedUtc,
    DateTimeOffset? CompletedUtc,
    string? CurrentAction,
    string? Error,
    string? ParentTaskName,
    IReadOnlyList<BackgroundTaskActivity> Activity);

public interface IBackgroundTaskSource
{
    event EventHandler? Updated;
    IReadOnlyList<BackgroundTaskSnapshot> GetTasks();
    int RemoveFinished();
    int RemoveFailed();
    bool Cancel(Guid id);
    bool Retry(Guid id);
}
