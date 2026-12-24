namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// The switch of a tool plugin on the plugin page, as it is right now.
/// </summary>
/// <remarks>
/// The switch is on only while the plugin works. A plugin somebody switched on and which changed
/// afterward therefore shows as off, until the user consents to the new version.
/// </remarks>
/// <param name="Plugin">The running plugin, or null when it does not run.</param>
/// <param name="IsOn">Whether the tools of the plugin may be used.</param>
/// <param name="IsLocked">Whether the user cannot change the switch.</param>
/// <param name="ShowsPluginFirst">Whether switching the plugin on shows the user what it does before anything happens.</param>
/// <param name="Tooltip">What the switch does, or why the user cannot change it.</param>
public sealed record ToolPluginSwitch(PluginTools? Plugin, bool IsOn, bool IsLocked, bool ShowsPluginFirst, string Tooltip)
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ToolPluginSwitch).Namespace, nameof(ToolPluginSwitch));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(ToolPluginSwitch).Namespace, nameof(ToolPluginSwitch));

    /// <summary>
    /// Gets the switch of a plugin.
    /// </summary>
    /// <param name="pluginId">The ID of the plugin.</param>
    /// <param name="trustService">Knows which plugins run and whether they may be used.</param>
    public static ToolPluginSwitch Of(Guid pluginId, ToolPluginTrustService trustService)
    {
        var plugin = trustService.Candidates.FirstOrDefault(candidate => candidate.Plugin.Id == pluginId)?.Plugin;
        if (plugin is null || !trustService.TryGetTrust(plugin, out var trust))
            return new ToolPluginSwitch(null, false, true, false, TB("This plugin is not running"));

        // A blocked plugin does not work, not even one the organization requires:
        if (trust.Status is ToolPluginTrustStatus.BLOCKED)
            return new ToolPluginSwitch(plugin, false, true, false, string.Join(" ", trust.BlockReasons.Select(reason => reason.Describe())));

        var isOn = trustService.IsUsable(plugin);
        if (PluginFactory.IsToolPluginActivationEnforced(pluginId))
            return new ToolPluginSwitch(plugin, isOn, true, false, TA("Your organization requires this plugin to stay enabled"));

        if (isOn)
            return new ToolPluginSwitch(plugin, true, false, false, TB("Disable plugin"));

        var tooltip = trust switch
        {
            { IsChangedSinceConsent: true } => TA("The plugin changed and needs your consent again"),
            { Status: ToolPluginTrustStatus.NEEDS_CONSENT } => TA("The plugin needs your consent"),
            _ => TB("Enable plugin"),
        };

        return new ToolPluginSwitch(plugin, false, false, trustService.ShowsPluginBeforeEnabling(trust), tooltip);
    }
}