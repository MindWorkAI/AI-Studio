using AIStudio.Settings;
using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Decides which tool plugins may be used.
/// </summary>
/// <remarks>
/// The first rule which applies decides about a plugin:
/// <br/><br/>
/// 1. A namespace belongs to one plugin. A namespace which the tools of AI Studio use for their settings
/// is taken: the registry would leave out the tools of the plugin. Otherwise, the higher authority wins
/// it, and plugins of the same authority block each other: otherwise, a plugin somebody installed could
/// take over a namespace which chats already select and under which secrets are kept.<br/>
/// 2. A plugin which the organization deployed is trusted.<br/>
/// 3. A plugin whose hash the organization approved is trusted, wherever it lies.<br/>
/// 4. Any other plugin is blocked when the organization allows only approved plugins, or when one of
/// its permissions is not allowed. Every such permission is named.<br/>
/// 5. Otherwise, the consent of the user to exactly this version decides.
/// <br/><br/>
/// Whether the preview is on, and whether a plugin is switched on, are questions of their own, see
/// ToolPluginTrustService.
/// </remarks>
internal static class ToolPluginTrustRules
{
    /// <summary>
    /// Decides about all running tool plugins together, since they may compete for a namespace.
    /// </summary>
    /// <param name="candidates">The running tool plugins.</param>
    /// <param name="namespacesOfApp">The settings owners of the tools of AI Studio, which no plugin may take as its namespace.</param>
    /// <param name="capabilities">The capabilities of the host, whose policies count for the permissions.</param>
    /// <param name="settingsManager">The settings, with what the organization decided and what the user consented to.</param>
    /// <returns>The decisions, by the ID of the plugin.</returns>
    public static IReadOnlyDictionary<Guid, ToolPluginTrust> Decide(IReadOnlyList<ToolPluginCandidate> candidates, IReadOnlySet<string> namespacesOfApp, ToolPluginCapabilities capabilities, SettingsManager settingsManager)
    {
        var data = settingsManager.ConfigurationData;
        var trustByPluginId = new Dictionary<Guid, ToolPluginTrust>();
        foreach (var candidate in candidates)
        {
            var plugin = candidate.Plugin;
            var approval = FindApproval(plugin, data.ToolPlugins.ApprovedToolPlugins);
            var consent = data.ToolPluginConsents.FirstOrDefault(consent => consent.PluginId == plugin.Id);
            var source = candidate switch
            {
                { IsDeployedByOrganization: true } => ToolPluginTrustSource.ORGANIZATION_DEPLOYED,
                _ when approval is not null => ToolPluginTrustSource.ORGANIZATION_APPROVED,
                _ => ToolPluginTrustSource.USER_INSTALLED,
            };

            var blockReasons = FindNamespaceConflicts(candidate, candidates, namespacesOfApp);
            if (source is ToolPluginTrustSource.USER_INSTALLED)
                blockReasons.AddRange(FindPolicyViolations(plugin, capabilities, settingsManager));

            var status = source switch
            {
                _ when blockReasons.Count > 0 => ToolPluginTrustStatus.BLOCKED,
                ToolPluginTrustSource.USER_INSTALLED when consent?.Covers(plugin) is not true => ToolPluginTrustStatus.NEEDS_CONSENT,
                _ => ToolPluginTrustStatus.TRUSTED,
            };

            trustByPluginId[plugin.Id] = new ToolPluginTrust(plugin.Id, plugin.Snapshot.Hash, source, status, approval, consent, blockReasons);
        }

        return trustByPluginId;
    }

    private static DataToolPluginApproval? FindApproval(PluginTools plugin, IEnumerable<DataToolPluginApproval> approvals)
    {
        var pluginHash = PluginApprovals.NormalizeHash(plugin.Snapshot.Hash);
        return pluginHash.Length is 0
            ? null
            : approvals.FirstOrDefault(approval => string.Equals(PluginApprovals.NormalizeHash(approval.PluginHash), pluginHash, StringComparison.Ordinal));
    }

    /// <summary>
    /// Finds what keeps a plugin from its namespace: the tools of AI Studio, or other plugins.
    /// </summary>
    /// <remarks>
    /// Whether the other plugin is switched on, or even trusted, does not matter: a conflict which came
    /// and went with a switch would hand the namespace from one plugin to the other.
    /// </remarks>
    private static List<ToolPluginBlockReason> FindNamespaceConflicts(ToolPluginCandidate candidate, IReadOnlyList<ToolPluginCandidate> candidates, IReadOnlySet<string> namespacesOfApp)
    {
        var pluginNamespace = candidate.Plugin.Manifest.Namespace;
        if (namespacesOfApp.Contains(pluginNamespace))
            return [new ToolPluginBlockReason(ToolPluginBlockReasonKind.NAMESPACE_OF_APP, pluginNamespace)];

        var competitors = candidates.Where(other => !ReferenceEquals(other, candidate) && string.Equals(other.Plugin.Manifest.Namespace, pluginNamespace, StringComparison.Ordinal)).ToList();
        if (competitors.FirstOrDefault(other => other.Authority > candidate.Authority) is { } winner)
            return [new ToolPluginBlockReason(ToolPluginBlockReasonKind.NAMESPACE_OF_ORGANIZATION, pluginNamespace, winner.Plugin.Name)];

        return competitors
            .Where(other => other.Authority == candidate.Authority)
            .Select(other => new ToolPluginBlockReason(ToolPluginBlockReasonKind.NAMESPACE_CONFLICT, pluginNamespace, other.Plugin.Name))
            .ToList();
    }

    /// <summary>
    /// Finds what the organization or the host does not allow a plugin which the user installed.
    /// </summary>
    private static List<ToolPluginBlockReason> FindPolicyViolations(PluginTools plugin, ToolPluginCapabilities capabilities, SettingsManager settingsManager)
    {
        var rules = settingsManager.ConfigurationData.ToolPlugins;
        if (!rules.AllowUserInstalledToolPlugins)
            return [new ToolPluginBlockReason(ToolPluginBlockReasonKind.ONLY_APPROVED_PLUGINS)];

        var violations = new List<ToolPluginBlockReason>();
        foreach (var permission in plugin.Manifest.Permissions)
        {
            if (!rules.AllowedPermissionKindsForUserInstalled.Contains(permission.Kind))
                violations.Add(new ToolPluginBlockReason(ToolPluginBlockReasonKind.PERMISSION_KIND_NOT_ALLOWED, permission.Key, permission.Kind));
            else if (capabilities.CheckPolicy(permission, ToolPluginTrustSource.USER_INSTALLED, settingsManager) is { } objection)
                violations.Add(new ToolPluginBlockReason(ToolPluginBlockReasonKind.PERMISSION_AGAINST_POLICY, permission.Key, objection));
        }

        return violations;
    }
}