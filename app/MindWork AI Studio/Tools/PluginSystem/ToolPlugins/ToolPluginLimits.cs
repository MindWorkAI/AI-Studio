namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// The limits the host sets for tool plugins, whatever a plugin declares.
/// </summary>
/// <remarks>
/// The limits for the files of a plugin are in ToolPluginFileLimits, which the build command
/// tool-plugin-hash checks as well.<br/><br/>
/// One limit is missing: LuaCSharp offers none for the memory a call takes. A plugin which builds a huge
/// string or table in a loop is stopped only by the time limit of its tool, and until then, it takes as
/// much memory as it gets. AI Studio would fail with it. Whoever approves a plugin or consents to it
/// accepts this risk, as for every program they run.
/// </remarks>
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
    /// How many lines one call of a tool may write into the log.
    /// </summary>
    /// <remarks>
    /// Every log line of the .NET server travels to the runtime, which drops lines once its queue is
    /// full. A plugin which logs in a loop would push out the lines of everything else. The lines
    /// beyond this limit are counted and reported once, at the end of the call.
    /// </remarks>
    public const int MAX_LOG_LINES_PER_CALL = 20;

    /// <summary>
    /// The largest whole number a double, and thus Lua and JavaScript, holds exactly: 2^53.
    /// </summary>
    public const double MAX_SAFE_INTEGER = 9_007_199_254_740_992d;

    /// <summary>
    /// Whether a number is whole, and small enough that Lua and JSON readers of every kind take it exactly.
    /// </summary>
    /// <param name="number">The number.</param>
    public static bool IsWholeNumber(double number) => Math.Floor(number) == number && Math.Abs(number) <= MAX_SAFE_INTEGER;

    /// <summary>
    /// How many characters one log line of a plugin may have.
    /// </summary>
    public const int MAX_LOG_LINE_LENGTH = 1_000;

    /// <summary>
    /// How many characters an error or a refusal of a plugin may have when it reaches the model and the user.
    /// </summary>
    public const int MAX_MESSAGE_LENGTH = 1_000;

    /// <summary>
    /// How deeply the result of a call may nest.
    /// </summary>
    /// <remarks>
    /// The limit also ends a table which contains itself, which Lua allows.
    /// </remarks>
    public const int MAX_RESULT_DEPTH = 32;

    /// <summary>
    /// How many values the result of a call may hold, all tables and their contents together.
    /// </summary>
    /// <remarks>
    /// The executor cuts every result to what the model may read anyway. This limit only keeps a
    /// plugin from building a huge result in memory first.
    /// </remarks>
    public const int MAX_RESULT_VALUES = 100_000;

    /// <summary>
    /// How many sources the result of a call may name.
    /// </summary>
    public const int MAX_SOURCES = 50;
}