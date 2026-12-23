namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// A running tool plugin, together with how much say it has through where it lies.
/// </summary>
/// <remarks>
/// Only the plugin factory knows the directories of the organization, so it ranks the plugins. What a
/// plugin says about itself, such as DEPLOYED_USING_CONFIG_SERVER, never counts here.
/// </remarks>
/// <param name="Plugin">The plugin.</param>
/// <param name="Authority">The rank of its directory, see PluginFactory.GetConfigurationAuthority: 0 for a plugin the user installed, more for one the organization deployed.</param>
public sealed record ToolPluginCandidate(PluginTools Plugin, int Authority)
{
    /// <summary>
    /// Whether the organization deployed the plugin with its configuration.
    /// </summary>
    public bool IsDeployedByOrganization => this.Authority > 0;
}