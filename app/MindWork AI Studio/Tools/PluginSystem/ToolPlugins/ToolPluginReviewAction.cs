namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// What the user can do about a tool plugin they look at, see ToolPluginReview.
/// </summary>
public enum ToolPluginReviewAction
{
    /// <summary>
    /// Nothing: the plugin works already, may not be used, or is another one by now.
    /// </summary>
    NONE,

    /// <summary>
    /// Consent to this version of the plugin, which also switches it on.
    /// </summary>
    CONSENT,

    /// <summary>
    /// Switch the plugin on, which needs no consent.
    /// </summary>
    ENABLE,
}