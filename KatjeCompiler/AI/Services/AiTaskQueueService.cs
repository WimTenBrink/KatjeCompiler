namespace KatjeCompiler.AI.Services;

public sealed class AiUserQuestionEventArgs(AiUserQuestion question, TaskCompletionSource<AiUserAnswer> response) : EventArgs
{
    public AiUserQuestion Question { get; } = question;
    public TaskCompletionSource<AiUserAnswer> Response { get; } = response;
}

public sealed class AiTaskQueueService : IDisposable, IAsyncDisposable, IBackgroundTaskSource
{
    private readonly Channel<AiTaskRecord> _channel = Channel.CreateBounded<AiTaskRecord>(new BoundedChannelOptions(256)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = false,
        SingleWriter = false
    });
    private readonly List<AiTaskRecord> _tasks = [];
    private readonly object _sync = new();
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Task[] _workers;
    private readonly Dictionary<Guid, int> _plannedTasksByRoot = [];
    private const int MaximumPlanDepth = 4;
    private const int MaximumPlannedTasksPerRoot = 64;
    private int _disposed;

    public event EventHandler? Updated;
    public event EventHandler<AiUserQuestionEventArgs>? UserQuestionRequested;

    public AiTaskQueueService(int maxDegreeOfParallelism = 4)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDegreeOfParallelism);
        _workers = Enumerable.Range(0, maxDegreeOfParallelism).Select(_ => Task.Run(ProcessQueueAsync)).ToArray();
    }

    public IReadOnlyList<AiTaskRecord> GetTasks()
    {
        lock (_sync) return _tasks.ToArray();
    }

    IReadOnlyList<BackgroundTaskSnapshot> IBackgroundTaskSource.GetTasks()
    {
        lock (_sync)
        {
            return _tasks.Select(task =>
            {
                AiTaskMessage[] messages;
                lock (task.Messages) messages = task.Messages.ToArray();
                BackgroundTaskStatus status = task.Status switch
                {
                    AiTaskStatus.Queued => BackgroundTaskStatus.Waiting,
                    AiTaskStatus.Running => BackgroundTaskStatus.Running,
                    AiTaskStatus.Succeeded => BackgroundTaskStatus.Completed,
                    AiTaskStatus.Failed => BackgroundTaskStatus.Failed,
                    AiTaskStatus.Cancelled => BackgroundTaskStatus.Cancelled,
                    _ => throw new InvalidOperationException($"Unsupported AI task status: {task.Status}.")
                };
                BackgroundTaskActivity[] activity = messages
                    .Where(message => message.Role is "Plan" or "Progress" or "Result" or "Error" ||
                        message.Role == "System" && message.Content.Length <= 240)
                    .Select(message => new BackgroundTaskActivity(message.Timestamp, message.Role, message.Content))
                    .ToArray();
                DateTimeOffset? started = messages.FirstOrDefault(message => message.Role == "System" && message.Content == "Task started.")?.Timestamp;
                string? currentAction = status == BackgroundTaskStatus.Running
                    ? messages.LastOrDefault(message => message.Role == "Progress")?.Content ??
                        messages.LastOrDefault(message => message.Role == "System" && message.Content.Length <= 240)?.Content
                    : null;
                return new BackgroundTaskSnapshot(task.Id, task.Name, string.IsNullOrWhiteSpace(task.Purpose) ? task.Name : task.Purpose,
                    "AI", status, task.CreatedUtc, started, task.CompletedUtc, currentAction, task.Error,
                    task.ParentTaskName, activity);
            }).OrderByDescending(task => task.CreatedUtc).ToArray();
        }
    }

    public async Task<T> Enqueue<T>(string name, Func<AiTaskContext, Task<T>> work, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(work);
        var completion = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        var task = new AiTaskRecord
        {
            Name = name,
            Purpose = name,
            Completion = completion,
            Work = async context => await work(context).ConfigureAwait(false)
        };
        lock (_sync) _tasks.Add(task);
        AddMessage(task, "System", "Task queued and waiting for an AI worker.");
        Log.Information("Action {Action} queued AI task {TaskName} ({TaskId})", "Queue AI task", task.Name, task.Id);
        if (cancellationToken.CanBeCanceled) task.CallerCancellation = cancellationToken.Register(() => Cancel(task.Id));
        try
        {
            await _channel.Writer.WriteAsync(task, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            task.CallerCancellation.Dispose();
            lock (_sync) _tasks.Remove(task);
            throw;
        }
        Updated?.Invoke(this, EventArgs.Empty);
        return await AwaitResultAsync<T>(completion.Task).ConfigureAwait(false);
    }

    public bool Cancel(Guid id)
    {
        AiTaskRecord? task;
        lock (_sync)
        {
            task = _tasks.FirstOrDefault(item => item.Id == id);
            if (task is null || task.Status is not (AiTaskStatus.Queued or AiTaskStatus.Running)) return false;
            bool wasQueued = task.Status == AiTaskStatus.Queued;
            if (wasQueued)
            {
                task.Status = AiTaskStatus.Cancelled;
                task.CompletedUtc = DateTimeOffset.UtcNow;
                task.Completion?.TrySetCanceled(task.Cancellation.Token);
            }
            AddMessage(task, "System", "Cancellation requested by the user; waiting for the worker to stop.");
            if (!wasQueued) AddMessage(task, "Progress", "Cancellation requested; waiting for the operation to stop.");
        }
        task.Cancellation.Cancel();
        Log.Information("Action {Action} requested cancellation for AI task {TaskName} ({TaskId})", "Cancel AI task", task.Name, task.Id);
        Updated?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool Remove(Guid id)
    {
        lock (_sync)
        {
            AiTaskRecord? task = _tasks.FirstOrDefault(item => item.Id == id);
            if (task is null || task.Status == AiTaskStatus.Running) return false;
            if (task.Status == AiTaskStatus.Queued)
            {
                task.Status = AiTaskStatus.Cancelled;
                task.Cancellation.Cancel();
                task.Completion?.TrySetCanceled(task.Cancellation.Token);
            }
            _tasks.Remove(task);
        }
        Updated?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public int RemoveFinished()
    {
        int removed;
        lock (_sync) removed = _tasks.RemoveAll(task => task.Status is AiTaskStatus.Succeeded or AiTaskStatus.Cancelled);
        if (removed > 0) Updated?.Invoke(this, EventArgs.Empty);
        return removed;
    }

    public int RemoveFailed()
    {
        int removed;
        lock (_sync) removed = _tasks.RemoveAll(task => task.Status == AiTaskStatus.Failed);
        if (removed > 0) Updated?.Invoke(this, EventArgs.Empty);
        return removed;
    }

    public bool Retry(Guid id)
    {
        AiTaskRecord? failed;
        lock (_sync) failed = _tasks.FirstOrDefault(task => task.Id == id && task.Status == AiTaskStatus.Failed);
        if (failed is null) return false;
        QueueRetry(failed);
        return true;
    }

    public int RetryFailed()
    {
        AiTaskRecord[] failed;
        lock (_sync) failed = _tasks.Where(task => task.Status == AiTaskStatus.Failed && task.Work is not null).ToArray();
        foreach (AiTaskRecord task in failed) QueueRetry(task);
        return failed.Length;
    }

    private void QueueRetry(AiTaskRecord oldTask)
    {
        var retry = new AiTaskRecord
        {
            Name = $"Retry: {oldTask.Name}",
            Purpose = oldTask.Purpose,
            ParentTaskId = oldTask.ParentTaskId,
            ParentTaskName = oldTask.ParentTaskName,
            Engine = oldTask.Engine,
            Model = oldTask.Model,
            KeyName = oldTask.KeyName,
            Work = oldTask.Work,
            Completion = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously)
        };
        AddMessage(retry, "System", $"Retrying failed task {oldTask.Id}.");
        _ = retry.Completion.Task.ContinueWith(task => _ = task.Exception,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
        lock (_sync) _tasks.Add(retry);
        if (!_channel.Writer.TryWrite(retry))
        {
            lock (_sync)
            {
                _tasks.Remove(retry);
                retry.Cancellation.Dispose();
            }
            throw new InvalidOperationException("The AI task queue is full or shutting down. Try again when a worker is available.");
        }
        Log.Information("Action {Action} queued retry {TaskName} ({TaskId}) for {OriginalTaskId}", "Retry AI task", retry.Name, retry.Id, oldTask.Id);
        Updated?.Invoke(this, EventArgs.Empty);
    }

    private Guid EnqueueFollowUp(AiTaskRecord parent, string name, string purpose, Func<AiTaskContext, Task> work)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        ArgumentNullException.ThrowIfNull(work);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (parent.Depth >= MaximumPlanDepth)
            throw new InvalidOperationException($"Task decomposition is limited to {MaximumPlanDepth} nested levels.");
        var completion = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = completion.Task.ContinueWith(task => _ = task.Exception,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
        var followUp = new AiTaskRecord
        {
            Name = name,
            Purpose = purpose,
            ParentTaskId = parent.Id,
            ParentTaskName = parent.Name,
            RootTaskId = parent.RootTaskId ?? parent.Id,
            Depth = parent.Depth + 1,
            Completion = completion,
            Work = async context =>
            {
                await work(context).ConfigureAwait(false);
                return null;
            }
        };
        AddMessage(followUp, "System", "Planned task queued and waiting for an AI worker.");
        Guid rootTaskId = parent.RootTaskId ?? parent.Id;
        lock (_sync)
        {
            int plannedCount = _plannedTasksByRoot.GetValueOrDefault(rootTaskId);
            if (plannedCount >= MaximumPlannedTasksPerRoot)
            {
                followUp.Cancellation.Dispose();
                throw new InvalidOperationException($"A task tree is limited to {MaximumPlannedTasksPerRoot} planned child tasks.");
            }
            _plannedTasksByRoot[rootTaskId] = plannedCount + 1;
            _tasks.Add(followUp);
        }
        followUp.CallerCancellation = parent.Cancellation.Token.Register(() => Cancel(followUp.Id));
        if (!_channel.Writer.TryWrite(followUp))
        {
            lock (_sync)
            {
                _tasks.Remove(followUp);
                int plannedCount = _plannedTasksByRoot.GetValueOrDefault(rootTaskId);
                if (plannedCount <= 1) _plannedTasksByRoot.Remove(rootTaskId);
                else _plannedTasksByRoot[rootTaskId] = plannedCount - 1;
                followUp.CallerCancellation.Dispose();
                followUp.Cancellation.Dispose();
            }
            throw new InvalidOperationException("The AI task queue is full or shutting down. Try again when a worker is available.");
        }
        Log.Information("Action {Action} queued follow-up AI task {TaskName} ({TaskId}) for {ParentTaskId}", "Queue AI follow-up task", followUp.Name, followUp.Id, parent.Id);
        Updated?.Invoke(this, EventArgs.Empty);
        return followUp.Id;
    }

    public Task<AiUserAnswer> AskUserAsync(AiUserQuestion question, CancellationToken cancellationToken)
    {
        var response = new TaskCompletionSource<AiUserAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        UserQuestionRequested?.Invoke(this, new AiUserQuestionEventArgs(question, response));
        return response.Task.WaitAsync(cancellationToken);
    }

    private async Task ProcessQueueAsync()
    {
        try
        {
            await foreach (AiTaskRecord task in _channel.Reader.ReadAllAsync(_shutdown.Token).ConfigureAwait(false))
            {
                lock (_sync)
                {
                    if (task.Status == AiTaskStatus.Cancelled)
                    {
                        task.CallerCancellation.Dispose();
                        task.Cancellation.Dispose();
                        continue;
                    }
                    task.Status = AiTaskStatus.Running;
                    task.CurrentAction = "Starting AI task";
                    AddMessage(task, "Plan", $"Objective: {task.Purpose}");
                    AddMessage(task, "System", "Task started.");
                    Log.Information("Action {Action} started AI task {TaskName} ({TaskId})", "Run AI task", task.Name, task.Id);
                }
                Updated?.Invoke(this, EventArgs.Empty);
                try
                {
                    using CancellationTokenSource linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token, task.Cancellation.Token);
                    var context = new AiTaskContext(task, AskUserAsync, EnqueueFollowUp, linkedCancellation.Token,
                        () => Updated?.Invoke(this, EventArgs.Empty));
                    using (AiTaskContext.Activate(context))
                    {
                        object? result = await task.Work!(context).ConfigureAwait(false);
                        task.Cancellation.Token.ThrowIfCancellationRequested();
                        lock (_sync)
                        {
                            if (task.Status == AiTaskStatus.Cancelled) throw new OperationCanceledException(task.Cancellation.Token);
                            task.Status = AiTaskStatus.Succeeded;
                            task.CurrentAction = null;
                            AddMessage(task, "System", "Task completed.");
                            Log.Information("Action {Action} completed AI task {TaskName} ({TaskId})", "Run AI task", task.Name, task.Id);
                            task.Completion!.TrySetResult(result);
                        }
                    }
                }
                catch (OperationCanceledException) when (_shutdown.IsCancellationRequested || task.Cancellation.IsCancellationRequested)
                {
                    lock (_sync)
                    {
                        task.Status = AiTaskStatus.Cancelled;
                        task.CurrentAction = null;
                        task.CompletedUtc = DateTimeOffset.UtcNow;
                        AddMessage(task, "System", _shutdown.IsCancellationRequested ? "Task cancelled during application shutdown." : "Task cancelled.");
                        task.Completion!.TrySetCanceled(task.Cancellation.Token);
                    }
                }
                catch (Exception) when (_shutdown.IsCancellationRequested || task.Cancellation.IsCancellationRequested)
                {
                    lock (_sync)
                    {
                        task.Status = AiTaskStatus.Cancelled;
                        task.CurrentAction = null;
                        task.CompletedUtc = DateTimeOffset.UtcNow;
                        AddMessage(task, "System", "Task cancelled.");
                        task.Completion!.TrySetCanceled(task.Cancellation.Token);
                    }
                }
                catch (Exception exception)
                {
                    lock (_sync)
                    {
                        if (task.Status == AiTaskStatus.Cancelled || _shutdown.IsCancellationRequested)
                        {
                            task.Status = AiTaskStatus.Cancelled;
                            task.Completion!.TrySetCanceled(task.Cancellation.Token);
                        }
                        else
                        {
                            string action = task.CurrentAction ?? task.Name;
                            task.Status = AiTaskStatus.Failed;
                            task.CurrentAction = null;
                            task.Error = exception.ToString();
                            AddMessage(task, "Error", exception.ToString());
                            Log.Error(exception, "Action {Action} failed for AI task {TaskName} ({TaskId})", action, task.Name, task.Id);
                            task.Completion!.TrySetException(exception);
                        }
                    }
                }
                finally
                {
                    task.CompletedUtc ??= DateTimeOffset.UtcNow;
                    task.CallerCancellation.Dispose();
                    Updated?.Invoke(this, EventArgs.Empty);
                }
            }
        }
        catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
        {
        }
    }

    private static void AddMessage(AiTaskRecord task, string role, string content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var message = new AiTaskMessage(DateTimeOffset.UtcNow, role, content);
        lock (task.Messages) task.Messages.Add(message);
        if (role == "System") task.CurrentAction = content;
        Log.Debug("Action {Action} updated AI task {TaskId} ({TaskName}) with {Role} status", role, task.Id, task.Name, role);
    }

    private static async Task<T> AwaitResultAsync<T>(Task<object?> task) => (T)(await task.ConfigureAwait(false))!;

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _channel.Writer.TryComplete();
        _shutdown.Cancel();
        try { await Task.WhenAll(_workers).ConfigureAwait(false); }
        finally
        {
            foreach (AiTaskRecord task in GetTasks())
            {
                task.CallerCancellation.Dispose();
                task.Cancellation.Dispose();
            }
            _shutdown.Dispose();
        }
    }

    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();
}
