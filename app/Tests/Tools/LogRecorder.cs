using Microsoft.Extensions.Logging;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Records what the code under test writes to the log, with the exception of each entry.
/// </summary>
/// <remarks>
/// The code under test may write from another thread while a test reads.
/// </remarks>
internal sealed class LogRecorder : ILogger
{
    private readonly Lock stateLock = new();
    private readonly List<LogEntry> entries = [];

    /// <summary>
    /// The entries so far, in the order they were written.
    /// </summary>
    public IReadOnlyList<LogEntry> Entries
    {
        get
        {
            lock (this.stateLock)
                return this.entries.ToList();
        }
    }

    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <inheritdoc />
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        var entry = new LogEntry(logLevel, formatter(state, exception), exception);
        lock (this.stateLock)
            this.entries.Add(entry);
    }
}