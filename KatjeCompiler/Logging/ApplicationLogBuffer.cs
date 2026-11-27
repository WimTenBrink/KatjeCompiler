using Serilog.Core;
using Serilog.Events;

namespace KatjeCompiler.Logging;

public sealed record ApplicationLogEntry(DateTimeOffset Timestamp, LogEventLevel Level, string Message, string? Exception,
    string? Action = null, IReadOnlyDictionary<string, string>? Properties = null)
{
    public string ToClipboardText()
    {
        var lines = new List<string> { $"[{Timestamp.ToLocalTime():yyyy-MM-dd HH:mm:ss.fff zzz}] [{Level}]" };
        if (!string.IsNullOrWhiteSpace(Action)) lines.Add($"Action: {Action}");
        lines.Add(Message);
        if (Properties is { Count: > 0 })
        {
            lines.Add("Properties:");
            lines.AddRange(Properties.OrderBy(property => property.Key, StringComparer.OrdinalIgnoreCase)
                .Select(property => $"{property.Key}: {property.Value}"));
        }
        if (!string.IsNullOrWhiteSpace(Exception))
        {
            lines.Add("Exception:");
            lines.Add(Exception);
        }
        return string.Join(Environment.NewLine, lines);
    }
}

public sealed class ApplicationLogBuffer : ILogEventSink
{
    private readonly int? _capacity;
    private readonly Queue<ApplicationLogEntry> _entries = new();
    private readonly object _sync = new();

    public event EventHandler? Updated;

    public ApplicationLogBuffer(int? capacity = null)
    {
        if (capacity is <= 0) throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be positive.");
        _capacity = capacity;
    }

    public void Emit(LogEvent logEvent)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        string? action = logEvent.Properties.TryGetValue("Action", out LogEventPropertyValue? actionValue)
            ? RenderPropertyValue(actionValue)
            : null;
        var properties = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string name, LogEventPropertyValue value) in logEvent.Properties)
        {
            if (!name.Equals("Action", StringComparison.OrdinalIgnoreCase))
                properties[name] = RenderPropertyValue(value);
        }
        lock (_sync)
        {
            _entries.Enqueue(new ApplicationLogEntry(logEvent.Timestamp, logEvent.Level, logEvent.RenderMessage(),
                logEvent.Exception?.ToString(), action, properties));
            while (_capacity is int capacity && _entries.Count > capacity) _entries.Dequeue();
        }
        Updated?.Invoke(this, EventArgs.Empty);
    }

    private static string RenderPropertyValue(LogEventPropertyValue value) =>
        value is ScalarValue { Value: string text } ? text : value.ToString();

    public IReadOnlyList<ApplicationLogEntry> GetNewestFirst()
    {
        lock (_sync) return _entries.OrderByDescending(entry => entry.Timestamp).ToArray();
    }

    public int Remove(IEnumerable<ApplicationLogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var toRemove = new HashSet<ApplicationLogEntry>(entries, ReferenceEqualityComparer.Instance);
        if (toRemove.Count == 0) return 0;
        int removed;
        lock (_sync)
        {
            ApplicationLogEntry[] retained = _entries.Where(entry => !toRemove.Contains(entry)).ToArray();
            removed = _entries.Count - retained.Length;
            _entries.Clear();
            foreach (ApplicationLogEntry entry in retained) _entries.Enqueue(entry);
        }
        if (removed > 0) Updated?.Invoke(this, EventArgs.Empty);
        return removed;
    }
}
