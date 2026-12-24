namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// A call of a tool plugin failed: its Lua code raised an error, or it returned something AI Studio cannot pass on.
/// </summary>
/// <remarks>
/// The message reaches the model and the user, so it is free of the secrets of the call and
/// shortened, see Of. The exception never carries the original one: an exception of the Lua runtime
/// may hold a secret in its message, and the executor logs the whole exception with all inner ones.
/// The runtime logs the original message itself, redacted.
/// </remarks>
/// <param name="message">The message, already redacted and shortened.</param>
public sealed class ToolPluginExecutionException(string message) : Exception(message)
{
    /// <summary>
    /// Builds the exception from a message which may hold secrets.
    /// </summary>
    /// <param name="message">What went wrong, as the plugin or the Lua runtime said it.</param>
    /// <param name="redactor">The redactor of the call.</param>
    /// <returns>The exception, with the secrets removed and the message shortened.</returns>
    public static ToolPluginExecutionException Of(string message, SecretRedactor redactor) => new(redactor.RedactAndShorten(message, ToolPluginLimits.MAX_MESSAGE_LENGTH));
}