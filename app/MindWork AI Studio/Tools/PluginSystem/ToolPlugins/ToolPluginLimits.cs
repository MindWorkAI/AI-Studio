namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// The limits the host sets for tool plugins, whatever a plugin declares.
/// </summary>
public static class ToolPluginLimits
{
    /// <summary>
    /// How long a call of a tool may take when its plugin states no TimeoutSeconds.
    /// </summary>
    public static readonly TimeSpan DEFAULT_TIMEOUT = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long a call of a tool may take at most, whatever its plugin states.
    /// </summary>
    /// <remarks>
    /// The chat waits for the call, and so does the user. A plugin which states more gets this.
    /// </remarks>
    public static readonly TimeSpan MAXIMUM_TIMEOUT = TimeSpan.FromSeconds(120);

    /// <summary>
    /// How many characters a key of a plugin table may have, such as the key of a tool or a connection.
    /// </summary>
    public const int MAX_KEY_LENGTH = 64;

    /// <summary>
    /// How many characters one sentence of a Confirmation may have.
    /// </summary>
    /// <remarks>
    /// The sentences stand on the confirmation of a call, between the question and the buttons. A
    /// longer text there hides what the call sends instead of showing it.
    /// </remarks>
    public const int MAX_CONFIRMATION_SENTENCE_LENGTH = 300;

    /// <summary>
    /// How deeply the parameter schema of a tool may nest.
    /// </summary>
    /// <remarks>
    /// A model fills a flat schema far more reliably than a deep one. The limit also ends a schema
    /// which contains itself, which a Lua table can do.
    /// </remarks>
    public const int MAX_SCHEMA_DEPTH = 8;
}