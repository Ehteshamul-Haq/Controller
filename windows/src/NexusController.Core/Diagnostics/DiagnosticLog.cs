using System.Collections.Concurrent;

namespace NexusController.Core.Diagnostics;

public enum DiagnosticLevel
{
    Info,
    Warning,
    Error
}

public sealed record DiagnosticEntry(
    DateTime TimestampUtc,
    DiagnosticLevel Level,
    string Source,
    string Message);

public sealed class DiagnosticLog
{
    private readonly ConcurrentQueue<DiagnosticEntry> _entries = new();
    private readonly int _maxEntries;

    public DiagnosticLog(int maxEntries = 250)
    {
        _maxEntries = maxEntries;
    }

    public event Action<DiagnosticEntry>? EntryAdded;

    public void Info(string source, string message) => Add(DiagnosticLevel.Info, source, message);
    public void Warn(string source, string message) => Add(DiagnosticLevel.Warning, source, message);
    public void Error(string source, string message) => Add(DiagnosticLevel.Error, source, message);

    public IReadOnlyList<DiagnosticEntry> Snapshot() => _entries.ToArray();

    private void Add(DiagnosticLevel level, string source, string message)
    {
        var entry = new DiagnosticEntry(DateTime.UtcNow, level, source, message);
        _entries.Enqueue(entry);
        while (_entries.Count > _maxEntries && _entries.TryDequeue(out _))
        {
        }
        EntryAdded?.Invoke(entry);
    }
}
