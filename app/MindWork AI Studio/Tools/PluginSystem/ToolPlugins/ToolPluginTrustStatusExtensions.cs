namespace AIStudio.Tools.PluginSystem.ToolPlugins;

public static class ToolPluginTrustStatusExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ToolPluginTrustStatusExtensions).Namespace, nameof(ToolPluginTrustStatusExtensions));

    /// <param name="status">Whether a tool plugin may be used, as far as trust decides it.</param>
    extension(ToolPluginTrustStatus status)
    {
        public string Name => status switch
        {
            ToolPluginTrustStatus.TRUSTED => TB("Trusted"),
            ToolPluginTrustStatus.NEEDS_CONSENT => TB("Consent needed"),

            _ => TB("Blocked"),
        };

        public string Icon => status switch
        {
            ToolPluginTrustStatus.TRUSTED => AppIcons.SECURITY_AUDIT_PASSED,
            ToolPluginTrustStatus.NEEDS_CONSENT => AppIcons.SECURITY_WARNING,

            _ => AppIcons.SECURITY_BLOCKED,
        };

        public Color Color => status switch
        {
            ToolPluginTrustStatus.TRUSTED => Color.Success,
            ToolPluginTrustStatus.NEEDS_CONSENT => Color.Warning,

            _ => Color.Error,
        };

        /// <summary>
        /// The color as CSS, for borders, which take no color of MudBlazor.
        /// </summary>
        public string BorderColor => status switch
        {
            ToolPluginTrustStatus.TRUSTED => "var(--mud-palette-success)",
            ToolPluginTrustStatus.NEEDS_CONSENT => "var(--mud-palette-warning)",

            _ => "var(--mud-palette-error)",
        };

        public Severity Severity => status switch
        {
            ToolPluginTrustStatus.TRUSTED => Severity.Success,
            ToolPluginTrustStatus.NEEDS_CONSENT => Severity.Warning,

            _ => Severity.Error,
        };
    }
}