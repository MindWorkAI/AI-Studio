namespace AIStudio.Tools.PluginSystem.ToolPlugins;

public static class ToolPluginChangeAreaExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ToolPluginChangeAreaExtensions).Namespace, nameof(ToolPluginChangeAreaExtensions));

    /// <param name="area">A part of a tool plugin which may differ from the version the user consented to.</param>
    extension(ToolPluginChangeArea area)
    {
        public string Name => area switch
        {
            ToolPluginChangeArea.NAMESPACE => TB("Namespace"),
            ToolPluginChangeArea.PERMISSION => TB("Permissions"),
            ToolPluginChangeArea.CONNECTION => TB("Connections"),
            ToolPluginChangeArea.COLLECTION => TB("Collections"),
            ToolPluginChangeArea.TOOL => TB("Tools"),

            _ => TB("Files"),
        };

        public string Icon => area switch
        {
            ToolPluginChangeArea.NAMESPACE => AppIcons.IDENTIFIER,
            ToolPluginChangeArea.PERMISSION => AppIcons.SECURITY,
            ToolPluginChangeArea.CONNECTION => AppIcons.KEY,
            ToolPluginChangeArea.COLLECTION => AppIcons.CATEGORY,
            ToolPluginChangeArea.TOOL => AppIcons.TOOL,

            _ => AppIcons.PLUGIN_STRUCTURE,
        };
    }
}