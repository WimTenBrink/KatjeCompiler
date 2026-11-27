using Desktop.WinForms;

namespace KatjeCompiler.Documents;

internal sealed record FileBrowserThumbnailResult(BrowserThumbnailTile Placeholder, Bitmap? Image, Exception? Error);

internal sealed class FileBrowserThumbnailService : IAsyncDisposable
{
    private static readonly SemaphoreSlim DecodeConcurrency = new(4, 4);
    private readonly CancellationTokenSource _shutdown;
    private readonly CancellationToken _cancellationToken;
    private readonly object _disposeLock = new();
    private readonly Channel<BrowserThumbnailTile> _requests = Channel.CreateBounded<BrowserThumbnailTile>(new BoundedChannelOptions(32)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleWriter = true,
        SingleReader = false
    });
    private readonly Channel<FileBrowserThumbnailResult> _results = Channel.CreateBounded<FileBrowserThumbnailResult>(new BoundedChannelOptions(16)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleWriter = false,
        SingleReader = true
    });
    private readonly Task[] _workers;
    private Task? _disposeTask;
    private bool _shutdownDisposed;
    private int _started;

    public FileBrowserThumbnailService(CancellationToken cancellationToken, int workerCount = 4)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(workerCount, 1);
        _shutdown = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _cancellationToken = _shutdown.Token;
        _workers = Enumerable.Range(0, workerCount).Select(_ => Task.Run(ProcessRequestsAsync)).ToArray();
    }

    public CancellationToken CancellationToken => _cancellationToken;
    public ChannelReader<FileBrowserThumbnailResult> Results => _results.Reader;

    public async Task ProcessAsync(IEnumerable<BrowserThumbnailTile> placeholders)
    {
        ArgumentNullException.ThrowIfNull(placeholders);
        if (Interlocked.Exchange(ref _started, 1) != 0)
            throw new InvalidOperationException("Thumbnail requests have already been submitted.");

        try
        {
            foreach (BrowserThumbnailTile placeholder in placeholders)
                await _requests.Writer.WriteAsync(placeholder, _shutdown.Token);
        }
        catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
        {
        }
        finally
        {
            _requests.Writer.TryComplete();
        }

        try
        {
            await Task.WhenAll(_workers);
        }
        finally
        {
            _results.Writer.TryComplete();
        }
    }

    public void Cancel()
    {
        lock (_disposeLock)
        {
            if (!_shutdownDisposed && !_shutdown.IsCancellationRequested)
                _shutdown.Cancel();
        }
    }

    private async Task ProcessRequestsAsync()
    {
        CancellationToken token = _shutdown.Token;
        try
        {
            await foreach (BrowserThumbnailTile placeholder in _requests.Reader.ReadAllAsync(token))
            {
                Bitmap? image = null;
                bool acquired = false;
                try
                {
                    await DecodeConcurrency.WaitAsync(token);
                    acquired = true;
                    image = await Task.Run(() => BrowserThumbnailTile.CreateThumbnail(placeholder.Entry.Path, 300), token);
                    await _results.Writer.WriteAsync(new FileBrowserThumbnailResult(placeholder, image, null), token);
                    image = null;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or ExternalException or OutOfMemoryException)
                {
                    await _results.Writer.WriteAsync(new FileBrowserThumbnailResult(placeholder, null, exception), token);
                }
                finally
                {
                    image?.Dispose();
                    if (acquired) DecodeConcurrency.Release();
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (_disposeLock)
            return new ValueTask(_disposeTask ??= DisposeCoreAsync());
    }

    private async Task DisposeCoreAsync()
    {
        lock (_disposeLock)
        {
            if (!_shutdown.IsCancellationRequested) _shutdown.Cancel();
            _requests.Writer.TryComplete();
        }
        try
        {
            await Task.WhenAll(_workers);
        }
        finally
        {
            while (_results.Reader.TryRead(out FileBrowserThumbnailResult? result)) result.Image?.Dispose();
            _results.Writer.TryComplete();
            lock (_disposeLock)
            {
                _shutdownDisposed = true;
                _shutdown.Dispose();
            }
        }
    }
}
