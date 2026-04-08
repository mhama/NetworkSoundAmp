using System.Collections.Concurrent;

namespace NetworkSoundAmp.Services;

public enum LogLevel
{
    Debug,
    Info,
    Warning,
    Error
}

public class LogEntry
{
    public DateTime Timestamp { get; init; }
    public LogLevel Level { get; init; }
    public string Message { get; init; } = string.Empty;
    public string? Source { get; init; }

    public override string ToString()
    {
        var src = Source != null ? $"[{Source}] " : "";
        return $"{Timestamp:HH:mm:ss.fff} [{Level}] {src}{Message}";
    }
}

public class Logger
{
    private readonly ConcurrentQueue<LogEntry> _entries = new();
    private const int MaxEntries = 1000;

    public event Action<LogEntry>? LogAdded;

    public void Log(LogLevel level, string message, string? source = null)
    {
        var entry = new LogEntry
        {
            Timestamp = DateTime.Now,
            Level = level,
            Message = message,
            Source = source
        };

        _entries.Enqueue(entry);

        while (_entries.Count > MaxEntries)
            _entries.TryDequeue(out _);

        LogAdded?.Invoke(entry);
    }

    public void Debug(string message, string? source = null) => Log(LogLevel.Debug, message, source);
    public void Info(string message, string? source = null) => Log(LogLevel.Info, message, source);
    public void Warning(string message, string? source = null) => Log(LogLevel.Warning, message, source);
    public void Error(string message, string? source = null) => Log(LogLevel.Error, message, source);

    public IEnumerable<LogEntry> GetEntries() => _entries.ToArray();
}
