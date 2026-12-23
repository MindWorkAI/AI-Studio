namespace AIStudio.Tools.PluginSystem.ToolPlugins;

public static class ToolPluginChangeKindExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ToolPluginChangeKindExtensions).Namespace, nameof(ToolPluginChangeKindExtensions));

    /// <param name="kind">How a part of a tool plugin differs from the version the user consented to.</param>
    extension(ToolPluginChangeKind kind)
    {
        public string Name => kind switch
        {
            ToolPluginChangeKind.ADDED => TB("New"),
            ToolPluginChangeKind.REMOVED => TB("Removed"),

            _ => TB("Changed"),
        };

        public Color Color => kind switch
        {
            ToolPluginChangeKind.ADDED => Color.Info,
            ToolPluginChangeKind.REMOVED => Color.Default,

            _ => Color.Warning,
        };
    }
}