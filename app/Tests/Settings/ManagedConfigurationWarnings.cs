using AIStudio.Settings;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Settings;

/// <summary>
/// Records the warnings ManagedConfiguration writes to the log.
/// </summary>
/// <remarks>
/// A fixture puts it into Program.LOGGER_FACTORY and restores the previous factory afterward. Every other
/// category gets a logger which writes nowhere. A type which keeps its logger in a static field, and happens to be
/// initialized during the test, would otherwise keep this recorder for the rest of the test run.
/// </remarks>
internal sealed class ManagedConfigurationWarnings : ILoggerFactory, ILogger
{
    private readonly List<string> warnings = [];

    public IReadOnlyList<string> Warnings => this.warnings;

    public ILogger CreateLogger(string categoryName) => categoryName == nameof(ManagedConfiguration) ? this : NullLogger.Instance;

    public void AddProvider(ILoggerProvider provider)
    {
    }

    public void Dispose()
    {
    }

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel is LogLevel.Warning;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (logLevel is LogLevel.Warning)
            this.warnings.Add(formatter(state, exception));
    }
}