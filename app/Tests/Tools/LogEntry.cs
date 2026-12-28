using Microsoft.Extensions.Logging;

namespace AIStudio.Tests.Tools;

/// <summary>
/// One entry of the log, as LogRecorder keeps it.
/// </summary>
/// <param name="Level">How serious the entry is.</param>
/// <param name="Message">The message, with its values filled in.</param>
/// <param name="Exception">The exception logged with the entry, whose stack trace the log shows.</param>
internal sealed record LogEntry(LogLevel Level, string Message, Exception? Exception);