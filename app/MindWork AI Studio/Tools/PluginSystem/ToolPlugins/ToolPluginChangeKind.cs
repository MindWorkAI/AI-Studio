namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// How a part of a tool plugin differs from the version the user consented to.
/// </summary>
public enum ToolPluginChangeKind
{
    /// <summary>
    /// The part is new.
    /// </summary>
    ADDED,

    /// <summary>
    /// The part was there before and is another one now.
    /// </summary>
    CHANGED,

    /// <summary>
    /// The part is gone.
    /// </summary>
    REMOVED,
}