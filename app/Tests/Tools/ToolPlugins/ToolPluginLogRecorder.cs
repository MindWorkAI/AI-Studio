using AIStudio.Tools.PluginSystem.ToolPlugins;

using Microsoft.Extensions.Logging;

namespace AIStudio.Tests.Tools.ToolPlugins;

/// <summary>
/// Keeps every line the runtime of tool plugins and the plugins themselves write into the log.
/// </summary>
/// <remarks>
/// A call may log from another thread than the test, so every access takes the lock.
/// </remarks>
internal sealed class ToolPluginLogRecorder : ILogger<ToolPluginRuntime>
{
    private readonly Lock linesLock = new();
    private readonly List<string> lines = [];

    /// <summary>
    /// The lines so far, each with the exception it carries, if any.
    /// </summary>
    public IReadOnlyList<string> Lines
    {
        get
        {
            lock (this.linesLock)
                return this.lines.ToList();
        }
    }

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        lock (this.linesLock)
            this.lines.Add(formatter(state, exception) + exception);
    }
}