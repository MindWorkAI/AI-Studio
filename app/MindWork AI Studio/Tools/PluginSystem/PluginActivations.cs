using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.PluginSystem;

/// <summary>
/// Applies what the approvals of an organization say about enabling plugins, for every type of plugin which knows approvals.
/// </summary>
internal static class PluginActivations
{
    private static readonly ILogger LOG = Program.LOGGER_FACTORY.CreateLogger(nameof(PluginActivations));

    /// <summary>
    /// Decides which plugins the organization enabled, and applies its defaults.
    /// </summary>
    /// <remarks>
    /// Approving a plugin only states that it is safe. Whether it is enabled is a second decision, and
    /// an organization expresses it with the Activate field of an approval. Without that field nothing
    /// changes: the plugin is approved, and the user switches it on.<br/><br/>
    /// The lists of the settings are never changed here, only copied: the plugin page and every request
    /// read them meanwhile, from other threads. The caller assigns the new lists, see PluginActivationResult.
    /// </remarks>
    /// <param name="plugins">The running plugins of one type.</param>
    /// <param name="approvals">The approvals for plugins of this type, one per hash.</param>
    /// <param name="currentAppliedActivations">The hashes whose default was applied already.</param>
    /// <param name="currentEnabledPlugins">The plugins the user enabled.</param>
    /// <param name="pluginKind">The type of the plugins, for the log, such as 'assistant plugin'.</param>
    /// <returns>Which plugins the organization enabled, and the new lists.</returns>
    public static PluginActivationResult Apply(IEnumerable<PluginActivationCandidate> plugins, IEnumerable<IPluginApproval> approvals, IReadOnlyList<string> currentAppliedActivations, IReadOnlyList<Guid> currentEnabledPlugins, string pluginKind)
    {
        var appliedActivations = currentAppliedActivations.ToList();
        var enabledPlugins = currentEnabledPlugins.ToList();
        var approvalsByHash = new Dictionary<string, IPluginApproval>(StringComparer.Ordinal);
        foreach (var approval in approvals)
            approvalsByHash[PluginApprovals.NormalizeHash(approval.PluginHash)] = approval;

        var enforcedActivations = new HashSet<Guid>();
        var defaultActivations = new HashSet<Guid>();
        var wereSettingsChanged = false;

        foreach (var plugin in plugins)
        {
            var pluginHash = PluginApprovals.NormalizeHash(plugin.PluginHash);
            if (!approvalsByHash.TryGetValue(pluginHash, out var approval) || !approval.Activate)
                continue;

            //
            // An approval is matched by its hash alone, without looking at where the plugin is stored:
            // a plugin the user placed themselves counts as approved as soon as its files are the
            // ones the organization approved. For an approval that is right, because the hash is the
            // code. For enabling a plugin on the user's behalf it is not enough: the organization would
            // then enforce a copy it never rolled out, cannot update, and cannot withdraw again. So we
            // ask for the rollout in addition to the approval:
            //
            if (!plugin.IsDeployed)
            {
                LOG.LogInformation($"Your organization asks for the {pluginKind} '{plugin.Name}' (id '{plugin.Id}') to be enabled, but it did not deploy this copy of the plugin. Ignoring the activation: the approval stays in place, and you decide about enabling it.");
                continue;
            }

            if (!approval.AllowUserOverride)
            {
                enforcedActivations.Add(plugin.Id);
                LOG.LogInformation($"Your organization requires the {pluginKind} '{plugin.Name}' (id '{plugin.Id}') to stay enabled.");
                continue;
            }

            defaultActivations.Add(plugin.Id);

            // An organization default is applied once. Afterwards the decision belongs to the user:
            if (appliedActivations.Contains(pluginHash))
                continue;

            appliedActivations.Add(pluginHash);
            wereSettingsChanged = true;

            if (enabledPlugins.Contains(plugin.Id))
                continue;

            enabledPlugins.Add(plugin.Id);
            LOG.LogInformation($"Enabled the {pluginKind} '{plugin.Name}' (id '{plugin.Id}') because your organization enables it by default. You may switch it off again.");
        }

        //
        // Forget the defaults we applied for plugins no approval asks for anymore. Otherwise, an
        // organization which rolls the same plugin out again later would find its default silently
        // ignored, because we would still consider it applied:
        //
        var leftOverActivations = appliedActivations.Where(hash => !IsDefaultActivation(approvalsByHash, hash)).ToList();
        foreach (var leftOverActivation in leftOverActivations)
        {
            appliedActivations.Remove(leftOverActivation);
            wereSettingsChanged = true;
        }

        if (leftOverActivations.Count > 0)
            LOG.LogInformation($"Forgot {leftOverActivations.Count} applied organization default(s) for activations of the kind '{pluginKind}', because your organization does not ask for them anymore.");

        return new PluginActivationResult(enforcedActivations, defaultActivations, wereSettingsChanged, appliedActivations, enabledPlugins);
    }

    private static bool IsDefaultActivation(Dictionary<string, IPluginApproval> approvalsByHash, string pluginHash)
        => approvalsByHash.TryGetValue(pluginHash, out var approval) && approval is { Activate: true, AllowUserOverride: true };
}