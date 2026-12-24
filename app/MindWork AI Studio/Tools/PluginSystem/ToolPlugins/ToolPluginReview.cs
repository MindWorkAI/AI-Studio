namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Everything AI Studio shows somebody who looks at one version of a tool plugin before they decide about it.
/// </summary>
/// <remarks>
/// It holds the version the user looks at, even when the plugin changes meanwhile: what they read must
/// not turn into something else below their eyes. Update tells whether that version still runs.
/// </remarks>
/// <param name="Plugin">The plugin, in the version the user looks at.</param>
/// <param name="Trust">What AI Studio decided about this version.</param>
/// <param name="Texts">The texts of the plugin as the model reads them.</param>
/// <param name="Changes">What differs from the version the user consented to before; empty when they do not have to consent again.</param>
/// <param name="Action">What the user can do about the plugin.</param>
/// <param name="IsOutdated">Whether this version does not run anymore, or tool plugins were switched off as a whole.</param>
public sealed record ToolPluginReview(PluginTools Plugin, ToolPluginTrust Trust, ToolPluginFilteredTexts Texts, IReadOnlyList<ToolPluginChange> Changes, ToolPluginReviewAction Action, bool IsOutdated)
{
    /// <summary>
    /// Puts together what there is to see about a running plugin.
    /// </summary>
    /// <param name="pluginId">The ID of the plugin.</param>
    /// <param name="trustService">Knows which plugins run and whether they may be used.</param>
    /// <param name="textFilter">Knows the texts of the plugins as the model reads them.</param>
    /// <returns>The review, or null when tool plugins are switched off, the plugin does not run, or its texts are still being checked.</returns>
    public static ToolPluginReview? Of(Guid pluginId, ToolPluginTrustService trustService, ToolPluginTextFilter textFilter)
    {
        var plugin = trustService.Candidates.FirstOrDefault(candidate => candidate.Plugin.Id == pluginId)?.Plugin;
        if (plugin is null || !trustService.IsPreviewEnabled || !trustService.TryGetTrust(plugin, out var trust) || !textFilter.TryGet(plugin, out var texts))
            return null;

        var changes = trust is { IsChangedSinceConsent: true, Consent: { } formerConsent } ? ToolPluginChange.Between(formerConsent, plugin) : [];
        return new ToolPluginReview(plugin, trust, texts, changes, ToolPluginReviewAction.NONE, false).Update(trustService);
    }

    /// <summary>
    /// Brings the decision about the same version up to date, after the plugins or the settings changed.
    /// </summary>
    /// <param name="trustService">Knows which plugins run and whether they may be used.</param>
    public ToolPluginReview Update(ToolPluginTrustService trustService)
    {
        if (!trustService.IsPreviewEnabled || !trustService.TryGetTrust(this.Plugin, out var trust))
            return this with { Action = ToolPluginReviewAction.NONE, IsOutdated = true };

        var action = trust.Status switch
        {
            ToolPluginTrustStatus.NEEDS_CONSENT => ToolPluginReviewAction.CONSENT,
            ToolPluginTrustStatus.TRUSTED when !trustService.IsUsable(this.Plugin) => ToolPluginReviewAction.ENABLE,

            _ => ToolPluginReviewAction.NONE,
        };

        return this with { Trust = trust, Action = action, IsOutdated = false };
    }
}