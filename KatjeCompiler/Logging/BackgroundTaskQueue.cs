using System.Threading.Channels;

namespace KatjeCompiler.Logging;

public sealed class BackgroundTaskQueue : IBackgroundTaskSource, IDisposable, IAsyncDisposable
{
    private readonly Channel<BackgroundTaskRecord> _channel;
    private readonly List<BackgroundTaskRecord> _tasks = [];
    private readonly object _sync = new();
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Task[] _workers;
    private int _disposed;

    public event EventHandler? Updated;

    public BackgroundTaskQueue(int capacity = 256, int maxDegreeOfParallelism = 4)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDegreeOfParallelism);
        _channel = Channel.CreateBounded<BackgroundTaskRecord>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = maxDegreeOfParallelism == 1,
            SingleWriter = false
        });
        _workers = Enumerable.Range(0, maxDegreeOfParallelism).Select(_ => Task.Run(ProcessQueueAsync)).ToArray();
    }

    public IReadOnlyList<BackgroundTaskSnapshot> GetTasks()
    {
        lock (_sync) return _tasks.OrderByDescending(task => task.CreatedUtc).Select(task => task.ToSnapshot()).ToArray();
    }

    public int RemoveFinished()
    {
        int removed;
        lock (_sync) removed = _tasks.RemoveAll(task => task.Status is BackgroundTaskStatus.Completed or BackgroundTaskStatus.Cancelled);
        if (removed > 0) Updated?.Invoke(this, EventArgs.Empty);
        return removed;
    }

    public int RemoveFailed()
    {
        int removed;
        lock (_sync) removed = _tasks.RemoveAll(task => task.Status == BackgroundTaskStatus.Failed);
        if (removed > 0) Updated?.Invoke(this, EventArgs.Empty);
        return removed;
    }

    public Task<T> EnqueueAsync<T>(string name, string purpose, Func<BackgroundTaskContext, Task<T>> work,
        string category = "General", string? parentTaskName = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        ArgumentNullException.ThrowIfNull(work);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        var task = new BackgroundTaskRecord(name, purpose, category, parentTaskName,
            async context => await work(context).ConfigureAwait(false));
        lock (_sync) _tasks.Add(task);
        AddActivity(task, "Queued", "Waiting for a background worker.");
        task.CallerCancellation = cancellationToken.Register(() => Cancel(task.Id));
        Updated?.Invoke(this, EventArgs.Empty);
        return EnqueueAndWaitAsync<T>(task, cancellationToken);
    }

    public Task EnqueueAsync(string name, string purpose, Func<BackgroundTaskContext, Task> work,
        string category = "General", string? parentTaskName = null, CancellationToken cancellationToken = default) =>
        EnqueueAsync<object?>(name, purpose, async context =>
        {
            await work(context).ConfigureAwait(false);
            return null;
        }, category, parentTaskName, cancellationToken);

    public bool Retry(Guid id)
    {
        BackgroundTaskRecord? failed;
        lock (_sync)
        {
            failed = _tasks.FirstOrDefault(task => task.Id == id &&
                task.Status is BackgroundTaskStatus.Failed or BackgroundTaskStatus.Cancelled);
            if (failed is null) return false;

            var retry = new BackgroundTaskRecord(failed.Name, failed.Purpose, failed.Category,
                $"Retry of {failed.Name}", failed.Work);
            _ = retry.Completion.Task.ContinueWith(static task => { _ = task.Exception; }, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            _tasks.Add(retry);
            AddActivity(retry, "Queued", $"Retry of task {failed.Id}.");
            if (!_channel.Writer.TryWrite(retry))
            {
                _tasks.Remove(retry);
                Log.Warning("Action {Action} could not queue retry for background task {TaskName} ({TaskId}) because the queue is full",
                    "Retry background task", failed.Name, failed.Id);
                return false;
            }
        }
        Log.Information("Action {Action} queued retry for background task {TaskName} ({TaskId})",
            "Retry background task", failed.Name, failed.Id);
        Updated?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool Cancel(Guid id)
    {
        BackgroundTaskRecord? task;
        lock (_sync)
        {
            task = _tasks.FirstOrDefault(item => item.Id == id);
            if (task is null || task.Status is not (BackgroundTaskStatus.Waiting or BackgroundTaskStatus.Running)) return false;
            if (task.Status == BackgroundTaskStatus.Waiting)
            {
                task.Status = BackgroundTaskStatus.Cancelled;
                task.CompletedUtc = DateTimeOffset.UtcNow;
                task.Completion.TrySetCanceled(task.Cancellation.Token);
            }
        }
        try { task.Cancellation.Cancel(); }
        catch (ObjectDisposedException) { }
        AddActivity(task, "Cancellation requested", "Cancellation was requested.");
        Updated?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private async Task<T> EnqueueAndWaitAsync<T>(BackgroundTaskRecord task, CancellationToken cancellationToken)
    {
        try
        {
            await _channel.Writer.WriteAsync(task, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Cancel(task.Id);
            task.CallerCancellation.Dispose();
            try { task.Cancellation.Dispose(); }
            catch (ObjectDisposedException) { }
            Updated?.Invoke(this, EventArgs.Empty);
            throw;
        }
        catch (ChannelClosedException exception)
        {
            lock (_sync)
            {
                task.Status = BackgroundTaskStatus.Failed;
                task.Error = exception.ToString();
                task.CompletedUtc = DateTimeOffset.UtcNow;
            }
            task.CallerCancellation.Dispose();
            task.Cancellation.Dispose();
            Log.Error(exception, "Action {Action} failed to enqueue background task {TaskName} ({TaskId})",
                "Enqueue background task", task.Name, task.Id);
            Updated?.Invoke(this, EventArgs.Empty);
            throw new InvalidOperationException("The background task queue is shutting down.", exception);
        }

        object? result = await task.Completion.Task.ConfigureAwait(false);
        return result is T typed ? typed : default!;
    }

    private async Task ProcessQueueAsync()
    {
        try
        {
            await foreach (BackgroundTaskRecord task in _channel.Reader.ReadAllAsync(_shutdown.Token).ConfigureAwait(false))
            {
                if (task.Status == BackgroundTaskStatus.Cancelled)
                {
                    task.CallerCancellation.Dispose();
                    task.Cancellation.Dispose();
                    continue;
                }

                lock (_sync)
                {
                    task.Status = BackgroundTaskStatus.Running;
                    task.StartedUtc = DateTimeOffset.UtcNow;
                    task.CurrentAction = "Starting";
                }
                Log.Information("Action {Action} started for background task {TaskName} ({TaskId})", "Process background task", task.Name, task.Id);
                AddActivity(task, "Started", task.Purpose);
                Updated?.Invoke(this, EventArgs.Empty);

                try
                {
                    using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token, task.Cancellation.Token);
                    object? result = await task.Work(new BackgroundTaskContext(task.Id, linked.Token, RecordActionAsync)).ConfigureAwait(false);
                    linked.Token.ThrowIfCancellationRequested();
                    bool cancelled;
                    lock (_sync)
                    {
                        cancelled = task.Status == BackgroundTaskStatus.Cancelled;
                        task.CurrentAction = null;
                        task.CompletedUtc ??= DateTimeOffset.UtcNow;
                        if (!cancelled)
                        {
                            task.Status = BackgroundTaskStatus.Completed;
                            task.Completion.TrySetResult(result);
                        }
                    }
                    if (cancelled)
                    {
                        AddActivity(task, "Cancelled", "Background task was cancelled.");
                        Log.Information("Action {Action} cancelled for background task {TaskName} ({TaskId})", "Process background task", task.Name, task.Id);
                    }
                    else
                    {
                        AddActivity(task, "Completed", "Background task completed.");
                        Log.Information("Action {Action} completed for background task {TaskName} ({TaskId})", "Process background task", task.Name, task.Id);
                    }
                }
                catch (OperationCanceledException) when (_shutdown.IsCancellationRequested || task.Cancellation.IsCancellationRequested)
                {
                    lock (_sync)
                    {
                        task.Status = BackgroundTaskStatus.Cancelled;
                        task.CurrentAction = null;
                        task.CompletedUtc = DateTimeOffset.UtcNow;
                        task.Completion.TrySetCanceled(task.Cancellation.Token);
                    }
                    AddActivity(task, "Cancelled", "Background task was cancelled.");
                    Log.Information("Action {Action} cancelled for background task {TaskName} ({TaskId})", "Process background task", task.Name, task.Id);
                }
                catch (Exception exception)
                {
                    string action;
                    lock (_sync)
                    {
                        action = task.CurrentAction ?? task.Name;
                        task.Status = BackgroundTaskStatus.Failed;
                        task.CurrentAction = null;
                        task.Error = exception.ToString();
                        task.CompletedUtc = DateTimeOffset.UtcNow;
                        task.Completion.TrySetException(exception);
                    }
                    AddActivity(task, "Failed", exception.ToString());
                    Log.Error(exception, "Action {Action} failed for background task {TaskName} ({TaskId})", action, task.Name, task.Id);
                }
                finally
                {
                    task.CallerCancellation.Dispose();
                    task.Cancellation.Dispose();
                    Updated?.Invoke(this, EventArgs.Empty);
                }
            }
        }
        catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
        {
        }
    }

    private void RecordActionAsync(Guid id, string action, string details, bool processed)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        BackgroundTaskRecord? task;
        lock (_sync)
        {
            task = _tasks.FirstOrDefault(item => item.Id == id);
            if (task is null) return;
            task.CurrentAction = action;
        }
        AddActivity(task, action, details);
        Log.Information("Action {Action} for background task {TaskName} ({TaskId}): {Details}", action, task.Name, task.Id, details);
        if (processed) Log.Information("Action {Action} processed an item for background task {TaskName} ({TaskId})", action, task.Name, task.Id);
        Updated?.Invoke(this, EventArgs.Empty);
    }

    private static void AddActivity(BackgroundTaskRecord task, string action, string details)
    {
        lock (task.Activity) task.Activity.Add(new BackgroundTaskActivity(DateTimeOffset.UtcNow, action, details));
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _channel.Writer.TryComplete();
        _shutdown.Cancel();
        try
        {
            await Task.WhenAll(_workers).ConfigureAwait(false);
        }
        finally
        {
            lock (_sync)
            {
                foreach (BackgroundTaskRecord task in _tasks)
                {
                    task.CallerCancellation.Dispose();
                    try { task.Cancellation.Cancel(); }
                    catch (ObjectDisposedException) { }
                    task.Cancellation.Dispose();
                    if (task.Status is BackgroundTaskStatus.Waiting or BackgroundTaskStatus.Running)
                    {
                        task.Status = BackgroundTaskStatus.Cancelled;
                        task.CompletedUtc = DateTimeOffset.UtcNow;
                    }
                    if (!task.Completion.Task.IsCompleted) task.Completion.TrySetCanceled();
                }
            }
            _shutdown.Dispose();
        }
    }

    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

    private sealed class BackgroundTaskRecord(string name, string purpose, string category, string? parentTaskName,
        Func<BackgroundTaskContext, Task<object?>> work)
    {
        public Guid Id { get; } = Guid.NewGuid();
        public string Name { get; } = name;
        public string Purpose { get; } = purpose;
        public string Category { get; } = category;
        public string? ParentTaskName { get; } = parentTaskName;
        public DateTimeOffset CreatedUtc { get; } = DateTimeOffset.UtcNow;
        public DateTimeOffset? StartedUtc { get; set; }
        public DateTimeOffset? CompletedUtc { get; set; }
        public BackgroundTaskStatus Status { get; set; } = BackgroundTaskStatus.Waiting;
        public string? CurrentAction { get; set; }
        public string? Error { get; set; }
        public List<BackgroundTaskActivity> Activity { get; } = [];
        public TaskCompletionSource<object?> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public CancellationTokenSource Cancellation { get; } = new();
        public CancellationTokenRegistration CallerCancellation { get; set; }
        public Func<BackgroundTaskContext, Task<object?>> Work { get; } = work;

        public BackgroundTaskSnapshot ToSnapshot()
        {
            BackgroundTaskActivity[] activity;
            lock (Activity) activity = Activity.ToArray();
            return new BackgroundTaskSnapshot(Id, Name, Purpose, Category, Status, CreatedUtc, StartedUtc, CompletedUtc,
                CurrentAction, Error, ParentTaskName, activity);
        }
    }
}

public sealed class BackgroundTaskContext(Guid taskId, CancellationToken cancellationToken,
    Action<Guid, string, string, bool> reportActivity)
{
    public Guid TaskId { get; } = taskId;
    public CancellationToken CancellationToken { get; } = cancellationToken;

    public void ReportAction(string action, string details) => reportActivity(TaskId, action, details, false);
    public void ReportProcessedItem(string action, string itemDescription) => reportActivity(TaskId, action, itemDescription, true);
}
