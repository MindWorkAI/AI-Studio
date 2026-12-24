namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Whether a tool plugin may be used, as far as trust decides it.
/// </summary>
/// <remarks>
/// A trusted plugin still has to be switched on, see ToolPluginTrustService.IsUsable.
/// </remarks>
public enum ToolPluginTrustStatus
{
    /// <summary>
    /// The organization vouches for the plugin, or the user consented to exactly this version of it.
    /// </summary>
    TRUSTED,

    /// <summary>
    /// The user has to consent first: they never did, or the plugin changed since.
    /// </summary>
    NEEDS_CONSENT,

    /// <summary>
    /// The plugin may not be used, whatever the user consents to.
    /// </summary>
    BLOCKED,
}