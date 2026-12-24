using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Knows which tool plugins are running and whether each of them may be used, and keeps what the user consents to.
/// </summary>
/// <remarks>
/// The decision itself is up to ToolPluginTrustRules. Its result is kept, because every request to a
/// model asks for it, once per tool. The preview and the switch of a plugin are not part of it: both
/// are read live, so that they take effect right away.<br/><br/>
/// Without the preview PRE_TOOL_PLUGINS_2026, no plugin is usable and nobody can consent to one. What
/// was consented to before stays as it is.
/// </remarks>
/// <param name="settingsManager">The settings, with the rules of the organization and the consents of the user.</param>
/// <param name="capabilities">The capabilities of the host, whose policies count for the permissions.</param>
/// <param name="logger">The logger.</param>
public sealed class ToolPluginTrustService(SettingsManager settingsManager, ToolPluginCapabilities capabilities, ILogger<ToolPluginTrustService> logger)
{
    private readonly Lock updateLock = new();
    private volatile Decisions current = new([], new Dictionary<Guid, ToolPluginTrust>());
    private volatile FrozenSet<string> namespacesOfApp = FrozenSet<string>.Empty;

    /// <summary>
    /// The running plugins together with what was decided about them. Replaced as a whole, never changed.
    /// </summary>
    /// <param name="Candidates">The running tool plugins.</param>
    /// <param name="TrustByPluginId">The decisions, by the ID of the plugin.</param>
    private sealed record Decisions(IReadOnlyList<ToolPluginCandidate> Candidates, IReadOnlyDictionary<Guid, ToolPluginTrust> TrustByPluginId);

    /// <summary>
    /// The running tool plugins.
    /// </summary>
    public IReadOnlyList<ToolPluginCandidate> Candidates => this.current.Candidates;

    /// <summary>
    /// Whether the preview of tool plugins is on, without which none of them may be used.
    /// </summary>
    public bool IsPreviewEnabled => PreviewFeatures.PRE_TOOL_PLUGINS_2026.IsEnabled(settingsManager);

    /// <summary>
    /// Names the settings owners of the tools of AI Studio, which no plugin may take as its namespace.
    /// </summary>
    /// <remarks>
    /// ToolPluginCoordinator names them once, before the plugins start. The registry would leave out the
    /// tools of such a plugin, since the settings owner belongs to the tools of the app; deciding so here
    /// lets the plugin page say why.
    /// </remarks>
    /// <param name="settingsOwnerIds">The settings owners of the tools of AI Studio.</param>
    public void ReserveNamespacesOfApp(IEnumerable<string> settingsOwnerIds)
    {
        lock (this.updateLock)
            this.namespacesOfApp = settingsOwnerIds.ToFrozenSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Replaces the running tool plugins and decides about them.
    /// </summary>
    /// <param name="candidates">All running tool plugins.</param>
    public void SetPlugins(IReadOnlyList<ToolPluginCandidate> candidates)
    {
        IReadOnlyDictionary<Guid, ToolPluginTrust> trustByPluginId;
        lock (this.updateLock)
        {
            trustByPluginId = ToolPluginTrustRules.Decide(candidates, this.namespacesOfApp, capabilities, settingsManager);
            this.current = new Decisions(candidates, trustByPluginId);
        }

        if (trustByPluginId.Count > 0)
            logger.LogInformation("{PluginCount} tool plugin(s) are running: {TrustedCount} trusted, {NeedsConsentCount} waiting for the consent of the user, {BlockedCount} blocked.", trustByPluginId.Count, CountOf(ToolPluginTrustStatus.TRUSTED), CountOf(ToolPluginTrustStatus.NEEDS_CONSENT), CountOf(ToolPluginTrustStatus.BLOCKED));

        int CountOf(ToolPluginTrustStatus status) => trustByPluginId.Values.Count(trust => trust.Status == status);
    }

    /// <summary>
    /// Decides about the running tool plugins again, after the settings changed.
    /// </summary>
    /// <returns>True when the source, the status, or the reasons of a block of a plugin are other ones now.</returns>
    public bool Refresh()
    {
        lock (this.updateLock)
        {
            var previous = this.current;
            var trustByPluginId = ToolPluginTrustRules.Decide(previous.Candidates, this.namespacesOfApp, capabilities, settingsManager);
            this.current = previous with { TrustByPluginId = trustByPluginId };

            return trustByPluginId.Values.Any(trust => previous.TrustByPluginId.GetValueOrDefault(trust.PluginId) is not { } previousTrust || previousTrust.Status != trust.Status || previousTrust.Source != trust.Source || !previousTrust.BlockReasons.SequenceEqual(trust.BlockReasons));
        }
    }

    /// <summary>
    /// Gets what was decided about a plugin.
    /// </summary>
    /// <param name="plugin">The plugin.</param>
    /// <param name="trust">The decision, or null when this version of the plugin is not running.</param>
    /// <returns>True when this version of the plugin is running.</returns>
    public bool TryGetTrust(PluginTools plugin, [NotNullWhen(true)] out ToolPluginTrust? trust)
    {
        if (this.current.TrustByPluginId.TryGetValue(plugin.Id, out trust) && string.Equals(trust.PluginHash, plugin.Snapshot.Hash, StringComparison.Ordinal))
            return true;

        trust = null;
        return false;
    }

    /// <summary>
    /// Whether the tools of a plugin may be used right now.
    /// </summary>
    /// <remarks>
    /// All of this has to hold: the preview is on, exactly this version of the plugin is running and
    /// trusted, and the plugin is switched on, by the user or by the organization.
    /// </remarks>
    /// <param name="plugin">The plugin.</param>
    public bool IsUsable(PluginTools plugin) => this.IsPreviewEnabled
        && this.TryGetTrust(plugin, out var trust)
        && trust.Status is ToolPluginTrustStatus.TRUSTED
        && settingsManager.IsPluginEnabled(plugin);

    /// <summary>
    /// Whether the user has to see what a plugin does before they switch it on.
    /// </summary>
    /// <remarks>
    /// A plugin nobody vouches for needs their consent to exactly this version. One of the organization
    /// is only introduced to them, and only the first time.<br/><br/>
    /// A plugin of the organization stays off until the user switches it on, unless an approval enables it
    /// with Activate, see PluginActivations. An approval states that a plugin is safe, not that the
    /// organization wants every user to have its tools; and a tool which the user never switched on comes
    /// as a surprise in a chat. The introduction tells them what the tools do and where they get their data.
    /// </remarks>
    /// <param name="trust">What was decided about the plugin.</param>
    public bool ShowsPluginBeforeEnabling(ToolPluginTrust trust) => trust switch
    {
        { Status: ToolPluginTrustStatus.NEEDS_CONSENT } => true,
        { Status: ToolPluginTrustStatus.TRUSTED, Source: not ToolPluginTrustSource.USER_INSTALLED } => !settingsManager.ConfigurationData.IntroducedToolPlugins.Contains(trust.PluginId),
        _ => false,
    };

    /// <summary>
    /// Switches a plugin on for the user, which they need not see first.
    /// </summary>
    /// <remarks>
    /// Refuses a plugin which ShowsPluginBeforeEnabling names, such as one which needs the consent of
    /// the user: only EnableAfterReviewAsync records that, once the user read what the plugin does.
    /// </remarks>
    /// <param name="pluginId">The ID of the plugin.</param>
    /// <param name="pluginHash">The hash of the version the user switched on.</param>
    /// <returns>True when the plugin works now. False when the preview is off, the plugin changed or is gone, it is blocked, or the user has to see it first.</returns>
    public Task<bool> EnableAsync(Guid pluginId, string pluginHash) => this.EnableAsync(pluginId, pluginHash, hasUserSeenPlugin: false);

    /// <summary>
    /// Switches a plugin on for the user after they read what it does, and records their consent when the plugin needs it.
    /// </summary>
    /// <remarks>
    /// Only ToolPluginConsentDialog calls this. The caller names the version the user saw. When the
    /// plugin changed while they were reading, nothing happens, since nobody read what is running now. A
    /// consent replaces the one to an earlier version.
    /// </remarks>
    /// <param name="pluginId">The ID of the plugin.</param>
    /// <param name="pluginHash">The hash of the version the user saw.</param>
    /// <returns>True when the plugin works now. False when the preview is off, the plugin changed or is gone, or it is blocked.</returns>
    public Task<bool> EnableAfterReviewAsync(Guid pluginId, string pluginHash) => this.EnableAsync(pluginId, pluginHash, hasUserSeenPlugin: true);

    private async Task<bool> EnableAsync(Guid pluginId, string pluginHash, bool hasUserSeenPlugin)
    {
        if (!this.IsPreviewEnabled)
            return false;

        var plugin = this.Candidates.FirstOrDefault(candidate => candidate.Plugin.Id == pluginId && string.Equals(candidate.Plugin.Snapshot.Hash, pluginHash, StringComparison.Ordinal))?.Plugin;
        if (plugin is null || !this.TryGetTrust(plugin, out var trust) || trust.Status is ToolPluginTrustStatus.BLOCKED)
            return false;

        if (!hasUserSeenPlugin && this.ShowsPluginBeforeEnabling(trust))
        {
            logger.LogWarning("Did not enable the tool plugin '{PluginName}' (id '{PluginId}'), because the user has to see what it does first.", plugin.Name, pluginId);
            return false;
        }

        // The lists are replaced instead of changed, since the settings may be written at the same time:
        var data = settingsManager.ConfigurationData;
        if (trust.Status is ToolPluginTrustStatus.NEEDS_CONSENT)
        {
            data.ToolPluginConsents = [..data.ToolPluginConsents.Where(consent => consent.PluginId != pluginId), ToolPluginConsent.To(plugin, DateTimeOffset.UtcNow)];
            logger.LogInformation("The user consented to the tool plugin '{PluginName}' (id '{PluginId}') with the hash '{PluginHash}'.", plugin.Name, pluginId, pluginHash);
        }
        else if (this.ShowsPluginBeforeEnabling(trust))
            data.IntroducedToolPlugins = [..data.IntroducedToolPlugins, pluginId];

        if (!data.EnabledPlugins.Contains(pluginId))
            data.EnabledPlugins = [..data.EnabledPlugins, pluginId];

        await this.StoreAndAnnounceAsync();
        return this.IsUsable(plugin);
    }

    /// <summary>
    /// Switches a plugin off for the user. Their consent stays, so switching it on again asks nothing.
    /// </summary>
    /// <remarks>
    /// Changes nothing for a plugin which the organization requires to stay enabled.
    /// </remarks>
    /// <param name="pluginId">The ID of the plugin.</param>
    public async Task DisableAsync(Guid pluginId)
    {
        var data = settingsManager.ConfigurationData;
        if (PluginFactory.IsToolPluginActivationEnforced(pluginId) || !data.EnabledPlugins.Contains(pluginId))
            return;

        data.EnabledPlugins = data.EnabledPlugins.Where(id => id != pluginId).ToList();
        await this.StoreAndAnnounceAsync();
    }

    private async Task StoreAndAnnounceAsync()
    {
        await settingsManager.StoreSettings();
        this.Refresh();
        await MessageBus.INSTANCE.SendMessage<bool>(null, Event.CONFIGURATION_CHANGED);
    }
}