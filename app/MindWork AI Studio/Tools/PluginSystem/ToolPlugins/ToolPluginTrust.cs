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
public sealed record ToolPluginTrust(Guid PluginId, string PluginHash, ToolPluginTrustSource Source, ToolPluginTrustStatus Status, DataToolPluginApproval? Approval, ToolPluginConsent? Consent, IReadOnlyList<ToolPluginBlockReason> BlockReasons);