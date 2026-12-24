namespace AIStudio.Tools.PluginSystem.ToolPlugins;

public static class ToolPluginTrustSourceExtensions
{
    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(ToolPluginTrustSourceExtensions).Namespace, nameof(ToolPluginTrustSourceExtensions));

    /// <param name="source">Who vouches for a tool plugin.</param>
    extension(ToolPluginTrustSource source)
    {
        public string Name => source switch
        {
            ToolPluginTrustSource.ORGANIZATION_DEPLOYED => TA("Provided by your organization"),
            ToolPluginTrustSource.ORGANIZATION_APPROVED => TA("Approved by your organization"),

            _ => TA("Installed by you"),
        };

        public string Icon => source switch
        {
            ToolPluginTrustSource.ORGANIZATION_DEPLOYED => AppIcons.ORGANIZATION,
            ToolPluginTrustSource.ORGANIZATION_APPROVED => AppIcons.VERIFIED_SOURCE,

            _ => AppIcons.USER,
        };
    }
}