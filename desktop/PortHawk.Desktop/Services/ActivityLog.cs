using System.Text.RegularExpressions;

namespace PortHawk.Desktop.Services;

public enum LogKind { Info, Command, Response, Success, Warning, Error }

public sealed record LogEntry(DateTime Time, LogKind Kind, string Text);

/// <summary>The activity log: connections, commands and transfers, with passwords hidden. Thread-safe.</summary>
public sealed class ActivityLog
{
    private readonly object _lock = new();
    private readonly List<LogEntry> _entries = new();
    public int Version { get; private set; }
    public event Action? Added;

    private static readonly Regex Pass = new(@"^(PASS)\s+.*$", RegexOptions.IgnoreCase);

    public void Add(LogKind kind, string text)
    {
        text = Pass.Replace(text, "$1 ********");
        lock (_lock)
        {
            _entries.Add(new LogEntry(DateTime.Now, kind, text));
            if (_entries.Count > 5000) _entries.RemoveRange(0, 1000);
            Version++;
        }
        Added?.Invoke();
    }

    public void Info(string t) => Add(LogKind.Info, t);
    public void Success(string t) => Add(LogKind.Success, t);
    public void Warn(string t) => Add(LogKind.Warning, t);
    public void Error(string t) => Add(LogKind.Error, t);

    public List<LogEntry> Snapshot()
    {
        lock (_lock) return new List<LogEntry>(_entries);
    }

    public void Clear()
    {
        lock (_lock) { _entries.Clear(); Version++; }
        Added?.Invoke();
    }

    public string Text() => string.Join("\n", Snapshot().Select(e => $"{e.Time:h:mm:ss tt}  {e.Text}"));
}
