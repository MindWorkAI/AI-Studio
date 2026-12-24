using AIStudio.Tools.PluginSystem.ToolPlugins;

namespace AIStudio.Tools.PluginSystem;

public static partial class PluginFactory
{
    /// <summary>
    /// The tool plugins your organization enabled without leaving the user a way to switch them off.
    /// </summary>
    /// <remarks>
    /// Not persisted and replaced as a whole, for the reasons given at ENFORCED_ASSISTANT_ACTIVATIONS.
    /// </remarks>
    private static IReadOnlySet<Guid> ENFORCED_TOOL_PLUGIN_ACTIVATIONS = new HashSet<Guid>();

    /// <summary>
    /// The tool plugins your organization enabled while leaving the user free to switch them off.
    /// </summary>
    private static IReadOnlySet<Guid> DEFAULT_TOOL_PLUGIN_ACTIVATIONS = new HashSet<Guid>();

    /// <summary>
    /// Whether your organization requires this tool plugin to stay enabled.
    /// </summary>
    /// <param name="pluginId">The ID of the plugin in question.</param>
    /// <returns>True when the user may not switch this tool plugin off.</returns>
    public static bool IsToolPluginActivationEnforced(Guid pluginId) => ENFORCED_TOOL_PLUGIN_ACTIVATIONS.Contains(pluginId);

    /// <summary>
    /// Whether your organization enables this tool plugin by default, leaving you free to switch it off again.
    /// </summary>
    /// <param name="pluginId">The ID of the plugin in question.</param>
    /// <returns>True when the organization asked for this tool plugin to be enabled by default.</returns>
    public static bool IsToolPluginActivationOrganizationDefault(Guid pluginId) => DEFAULT_TOOL_PLUGIN_ACTIVATIONS.Contains(pluginId);

    /// <summary>
    /// Applies what the approvals of your organization say about enabling tool plugins.
    /// </summary>
    /// <remarks>
    /// Works like RefreshEnterpriseAssistantActivations, with one difference: whether your organization
    /// deployed a plugin follows from its directory alone, never from what the plugin says about itself.
    /// Only ToolPluginCoordinator calls this, and only while the preview of tool plugins is on.
    /// </remarks>
    /// <param name="candidates">The running tool plugins.</param>
    /// <returns>True when the settings were changed and have to be stored, otherwise false.</returns>
    internal static bool RefreshToolPluginActivations(IReadOnlyList<ToolPluginCandidate> candidates)
    {
        var data = SettingsManagerAccess.ConfigurationData;
        var activationCandidates = candidates.Select(candidate => new PluginActivationCandidate(candidate.Plugin.Id, candidate.Plugin.Name, candidate.Plugin.Snapshot.Hash, candidate.IsDeployedByOrganization)).ToList();
        var activations = PluginActivations.Apply(activationCandidates, data.ToolPlugins.ApprovedToolPlugins, data.AppliedEnterpriseToolPluginActivations, data.EnabledPlugins, PluginApprovals.TOOL_PLUGIN_KIND);
        ENFORCED_TOOL_PLUGIN_ACTIVATIONS = activations.Enforced;
        DEFAULT_TOOL_PLUGIN_ACTIVATIONS = activations.Defaults;
        if (activations.WereSettingsChanged)
        {
            data.AppliedEnterpriseToolPluginActivations = activations.AppliedActivations;
            data.EnabledPlugins = activations.EnabledPlugins;
        }

        return activations.WereSettingsChanged;
    }

    /// <summary>
    /// Collects the running tool plugins, each with the rank of its directory.
    /// </summary>
    private static List<ToolPluginCandidate> GetToolPluginCandidates() => RUNNING_PLUGINS
        .OfType<PluginTools>()
        .Select(plugin => new ToolPluginCandidate(plugin, GetConfigurationAuthority(plugin.PluginPath)))
        .ToList();
}