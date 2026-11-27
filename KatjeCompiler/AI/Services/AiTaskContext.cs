namespace KatjeCompiler.AI.Services;

public sealed class AiTaskContext(
    AiTaskRecord task,
    Func<AiUserQuestion, CancellationToken, Task<AiUserAnswer>> askUser,
    Func<AiTaskRecord, string, string, Func<AiTaskContext, Task>, Guid> enqueueFollowUp,
    CancellationToken cancellationToken,
    Action? updated = null)
{
    private static readonly AsyncLocal<AiTaskContext?> ActiveContext = new();

    public static AiTaskContext? Current => ActiveContext.Value;
    public Guid TaskId { get; } = task.Id;
    public CancellationToken CancellationToken { get; } = cancellationToken;

    public void SetProviderMetadata(string engine, string model, string keyName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(engine);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        ArgumentException.ThrowIfNullOrWhiteSpace(keyName);
        task.Engine = engine;
        task.Model = model;
        task.KeyName = keyName;
        updated?.Invoke();
    }

    internal static IDisposable Activate(AiTaskContext context)
    {
        AiTaskContext? previous = ActiveContext.Value;
        ActiveContext.Value = context;
        return new ContextScope(previous);
    }

    public void AddInteractionMessage(string role, string content)
    {
        lock (task.Messages)
        {
            if (task.Messages.Any(message => message.Role == role && message.Content == content)) return;
        }
        AddMessage(role, content);
    }

    public Guid EnqueueFollowUp(string name, Func<AiTaskContext, Task> work)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(work);
        AddMessage("Plan", $"Queued follow-up AI task: {name}");
        return enqueueFollowUp(task, name, name, work);
    }

    public IReadOnlyList<Guid> QueuePlan(string objective, IReadOnlyList<AiTaskPlanStep> steps)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objective);
        ArgumentNullException.ThrowIfNull(steps);
        if (steps.Count is 0 or > 12)
            throw new ArgumentOutOfRangeException(nameof(steps), "A plan must contain between 1 and 12 queued steps.");
        if (steps.Any(step => step is null || string.IsNullOrWhiteSpace(step.Name) ||
            string.IsNullOrWhiteSpace(step.Purpose) || step.Work is null))
            throw new ArgumentException("Every plan step needs a name, purpose, and work handler.", nameof(steps));
        if (steps.Select(step => step.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != steps.Count)
            throw new ArgumentException("Plan step names must be unique.", nameof(steps));

        CancellationToken.ThrowIfCancellationRequested();
        AddMessage("Plan", $"Objective: {objective.Trim()}{Environment.NewLine}" +
            string.Join(Environment.NewLine, steps.Select((step, index) => $"{index + 1}. {step.Name.Trim()}: {step.Purpose.Trim()}")));
        var taskIds = new List<Guid>(steps.Count);
        foreach (AiTaskPlanStep step in steps)
        {
            CancellationToken.ThrowIfCancellationRequested();
            Guid id = enqueueFollowUp(task, step.Name.Trim(), step.Purpose.Trim(), step.Work);
            taskIds.Add(id);
        }
        AddMessage("Progress", $"Queued {taskIds.Count} planned follow-up task(s).");
        return taskIds;
    }

    public void ReportProgress(string update)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(update);
        AddMessage("Progress", update.Trim());
    }

    public void ReportDecisionSummary(string summary)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(summary);
        AddMessage("Plan", $"Decision summary: {summary.Trim()}");
    }

    public void ReportResult(string result)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(result);
        AddMessage("Result", result.Trim());
    }

    public void AddMessage(string role, string content)
    {
        lock (task.Messages)
        {
            task.Messages.Add(new AiTaskMessage(DateTimeOffset.Now, role, content));
        }
        updated?.Invoke();
    }

    public Task<AiUserAnswer> AskUserAsync(AiUserQuestion question, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(question);
        if (string.IsNullOrWhiteSpace(question.Question))
        {
            throw new ArgumentException("The AI question must contain text.", nameof(question));
        }
        AddMessage("AI question", question.Question);
        return askUser(question, cancellationToken);
    }

    private sealed class ContextScope(AiTaskContext? previous) : IDisposable
    {
        private AiTaskContext? _previous = previous;
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            ActiveContext.Value = _previous;
            _previous = null;
        }
    }
}
