namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Who vouches for a tool plugin.
/// </summary>
/// <remarks>
/// The host decides this by where the plugin lies and by its hash, never by what the plugin says
/// about itself.
/// </remarks>
public enum ToolPluginTrustSource
{
    /// <summary>
    /// The organization deployed the plugin with its configuration.
    /// </summary>
    ORGANIZATION_DEPLOYED,

    /// <summary>
    /// The organization approved the hash of the plugin, wherever the plugin came from.
    /// </summary>
    ORGANIZATION_APPROVED,

    /// <summary>
    /// The user installed the plugin, and nobody else vouches for it.
    /// </summary>
    USER_INSTALLED,
}