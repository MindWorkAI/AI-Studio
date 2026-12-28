using Microsoft.Extensions.Logging;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Records what the code under test writes to the log, with the exception of each entry.
/// </summary>
internal sealed class LogRecorder : ILogger
{
    private readonly List<LogEntry> entries = [];

    /// <summary>
    /// The entries, in the order they were written.
    /// </summary>
    public IReadOnlyList<LogEntry> Entries => this.entries;

    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <inheritdoc />
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => this.entries.Add(new LogEntry(logLevel, formatter(state, exception), exception));
}