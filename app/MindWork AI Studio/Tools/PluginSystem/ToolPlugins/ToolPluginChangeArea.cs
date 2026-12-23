namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// The part of a tool plugin which is different from the version the user consented to.
/// </summary>
/// <remarks>
/// The order is the one in which the user reads the changes: what the plugin may reach comes first.
/// </remarks>
public enum ToolPluginChangeArea
{
    /// <summary>
    /// The namespace of the plugin.
    /// </summary>
    NAMESPACE,

    /// <summary>
    /// A permission, named by its key.
    /// </summary>
    PERMISSION,

    /// <summary>
    /// A connection, or one of the fields users enter for it, named by its key.
    /// </summary>
    CONNECTION,

    /// <summary>
    /// A collection: its texts, its tools, or which providers may get its data. Named by its key.
    /// </summary>
    COLLECTION,

    /// <summary>
    /// A tool: its texts, its arguments, or what it may do. Named by its key.
    /// </summary>
    TOOL,

    /// <summary>
    /// A file, named by its path relative to the plugin directory.
    /// </summary>
    FILE,
}