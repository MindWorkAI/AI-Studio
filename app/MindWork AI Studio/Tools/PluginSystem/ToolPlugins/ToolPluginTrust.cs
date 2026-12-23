using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// What AI Studio decided about one version of a tool plugin, see ToolPluginTrustRules.
/// </summary>
/// <param name="PluginId">The ID of the plugin.</param>
/// <param name="PluginHash">The hash of the version the decision is about.</param>
/// <param name="Source">Who vouches for the plugin.</param>
/// <param name="Status">Whether the plugin may be used.</param>
/// <param name="Approval">The approval of the organization for this version, or null when there is none.</param>
/// <param name="Consent">What the user consented to last, maybe for another version of the plugin, or null when they never did. A changed plugin is compared with it.</param>
/// <param name="BlockReasons">Why the plugin may not be used; empty unless it is blocked.</param>
public sealed record ToolPluginTrust(Guid PluginId, string PluginHash, ToolPluginTrustSource Source, ToolPluginTrustStatus Status, DataToolPluginApproval? Approval, ToolPluginConsent? Consent, IReadOnlyList<ToolPluginBlockReason> BlockReasons)
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ToolPluginTrust).Namespace, nameof(ToolPluginTrust));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(ToolPluginTrust).Namespace, nameof(ToolPluginTrust));

    /// <summary>
    /// Whether the user consented to another version of the plugin and has to consent again.
    /// </summary>
    public bool IsChangedSinceConsent => this.Status is ToolPluginTrustStatus.NEEDS_CONSENT && this.Consent is not null;

    /// <summary>
    /// Says in one sentence what the decision means, in the language of the app.
    /// </summary>
    public string Describe() => this.Status switch
    {
        ToolPluginTrustStatus.BLOCKED => TB("AI Studio does not use this plugin."),
        ToolPluginTrustStatus.NEEDS_CONSENT when this.IsChangedSinceConsent => TA("The plugin changed since you allowed it. AI Studio does not use it until you allow the new version."),
        ToolPluginTrustStatus.NEEDS_CONSENT => TA("The AI can use the tools of this plugin only after you allowed it."),

        _ when this.Source is ToolPluginTrustSource.ORGANIZATION_DEPLOYED => TA("Your organization provides this plugin, so it needs no consent from you."),
        _ when this.Source is ToolPluginTrustSource.ORGANIZATION_APPROVED => TA("Your organization approved this version of the plugin, so it needs no consent from you."),
        _ => TA("You allowed this version of the plugin."),
    };
}