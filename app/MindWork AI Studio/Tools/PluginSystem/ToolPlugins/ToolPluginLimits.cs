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

    /// <summary>
    /// How many files a tool plugin may have, of every kind.
    /// </summary>
    public const int MAX_FILES = 256;

    /// <summary>
    /// How many bytes one Lua file of a tool plugin may have.
    /// </summary>
    public const long MAX_LUA_FILE_SIZE = 1024 * 1024;

    /// <summary>
    /// How many bytes all Lua files of a tool plugin may have together.
    /// </summary>
    /// <remarks>
    /// AI Studio keeps them in memory for as long as the plugin is loaded, see PluginCodeSnapshot.
    /// </remarks>
    public const long MAX_LUA_SIZE = 4 * 1024 * 1024;

    /// <summary>
    /// How many bytes all files of a tool plugin may have together, of every kind.
    /// </summary>
    /// <remarks>
    /// AI Studio reads every file for the hash whenever it loads the plugins, e.g., at every start. Lua
    /// reaches no file but its modules, so a plugin has no use for large files anyway.
    /// </remarks>
    public const long MAX_PLUGIN_SIZE = 64 * 1024 * 1024;
}