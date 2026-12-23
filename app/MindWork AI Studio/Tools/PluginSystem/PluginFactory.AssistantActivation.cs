using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem.Assistants;

namespace AIStudio.Tools.PluginSystem;

public static partial class PluginFactory
{
    /// <summary>
    /// The assistant plugins your organization enabled without leaving the user a way to switch them off.
    /// </summary>
    /// <remarks>
    /// This is deliberately not persisted. Such an activation is decided live from the approvals of
    /// your organization, so it ends the moment the approval does, without anything to clean up. The
    /// field is replaced as a whole instead of being edited in place, so a reload never lets the user
    /// interface observe a half-built state.
    /// </remarks>
    private static IReadOnlySet<Guid> ENFORCED_ASSISTANT_ACTIVATIONS = new HashSet<Guid>();

    /// <summary>
    /// The assistant plugins your organization enabled while leaving the user free to switch them off.
    /// </summary>
    /// <remarks>
    /// This is not what decides the activation: such a default is applied once and then belongs to the
    /// user, which is what the applied activations in the settings remember. We keep the plugins it
    /// concerns so that the user interface can say where the activation came from, whether the default
    /// was applied just now or during an earlier start.
    /// </remarks>
    private static IReadOnlySet<Guid> DEFAULT_ASSISTANT_ACTIVATIONS = new HashSet<Guid>();

    /// <summary>
    /// Whether your organization requires this assistant plugin to stay enabled.
    /// </summary>
    /// <param name="pluginId">The ID of the plugin in question.</param>
    /// <returns>True when the user may not switch this assistant plugin off.</returns>
    public static bool IsAssistantActivationEnforced(Guid pluginId) => ENFORCED_ASSISTANT_ACTIVATIONS.Contains(pluginId);

    /// <summary>
    /// Whether your organization enables this assistant plugin by default, leaving you free to switch
    /// it off again.
    /// </summary>
    /// <param name="pluginId">The ID of the plugin in question.</param>
    /// <returns>True when the organization asked for this assistant plugin to be enabled by default.</returns>
    public static bool IsAssistantActivationOrganizationDefault(Guid pluginId) => DEFAULT_ASSISTANT_ACTIVATIONS.Contains(pluginId);

    /// <summary>
    /// Applies what the approvals of your organization say about enabling assistant plugins.
    /// </summary>
    /// <remarks>
    /// Approving an assistant plugin only states that it is safe. Whether it is enabled is a second
    /// decision, and an organization expresses it with the Activate field of an approval. Without that
    /// field nothing changes: the plugin is approved, and the user switches it on. PluginActivations
    /// applies this for every type of plugin.<br/><br/>
    /// We read the approvals as they are stored, which is the same source the security card uses. They
    /// survive a configuration plugin which failed to load, so one broken configuration cannot
    /// silently withdraw what an organization enabled.<br/><br/>
    /// Call this once all plugins are running and the effective approvals were recomputed.
    /// </remarks>
    /// <returns>True when the settings were changed and have to be stored, otherwise false.</returns>
    private static bool RefreshEnterpriseAssistantActivations()
    {
        var data = SettingsManagerAccess.ConfigurationData;
        var candidates = RUNNING_PLUGINS
            .OfType<PluginAssistants>()
            .Select(plugin => new PluginActivationCandidate(plugin.Id, plugin.Name, plugin.ComputeAuditHash(), AVAILABLE_PLUGINS.FirstOrDefault(availablePlugin => availablePlugin.Id == plugin.Id) is { IsManagedByConfigServer: true }))
            .ToList();

        var activations = PluginActivations.Apply(candidates, data.AssistantPluginAudit.EnterpriseApprovedPlugins, data.AppliedEnterpriseAssistantActivations, data.EnabledPlugins, "assistant plugin");
        ENFORCED_ASSISTANT_ACTIVATIONS = activations.Enforced;
        DEFAULT_ASSISTANT_ACTIVATIONS = activations.Defaults;
        if (activations.WereSettingsChanged)
        {
            data.AppliedEnterpriseAssistantActivations = activations.AppliedActivations;
            data.EnabledPlugins = activations.EnabledPlugins;
        }

        return activations.WereSettingsChanged;
    }

    /// <summary>
    /// Whether your organization deployed this assistant plugin itself.
    /// </summary>
    /// <remarks>
    /// Rules of your organization which keep plugins of others away, e.g., disabled categories, never
    /// apply to its own plugins. Two things prove that a plugin is one of them: it is stored below the
    /// directory of a configuration plugin, or it declares DEPLOYED_USING_CONFIG_SERVER and your
    /// organization approved exactly its code, e.g., when an MDM solution rolls it out. The declaration
    /// alone proves nothing, because any plugin from the internet can make it. The approval alone does
    /// not either: it states that a plugin is safe, not that the organization wants it.
    /// </remarks>
    /// <param name="plugin">The assistant plugin in question.</param>
    /// <param name="approvals">The approvals of your organization, i.e., DataAssistantPluginAudit.EnterpriseApprovedPlugins.</param>
    /// <returns>True when your organization deployed the plugin itself.</returns>
    public static bool IsAssistantDeployedByOrganization(PluginAssistants plugin, IEnumerable<DataAssistantPluginEnterpriseApproval> approvals)
    {
        if (IsOrganizationConfigurationPath(plugin.PluginPath))
            return true;

        if (!plugin.IsManagedByConfigServer)
            return false;

        var pluginHash = PluginApprovals.NormalizeHash(plugin.ComputeAuditHash());
        return pluginHash.Length > 0 && approvals.Any(approval => string.Equals(PluginApprovals.NormalizeHash(approval.PluginHash), pluginHash, StringComparison.Ordinal));
    }
}