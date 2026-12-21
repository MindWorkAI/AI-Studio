using AIStudio.Settings;
using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.PluginSystem;

public static class PluginTypeExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(PluginTypeExtensions).Namespace, nameof(PluginTypeExtensions));

    extension(PluginType type)
    {
        public string Name => type switch
        {
            PluginType.LANGUAGE => TB("Language plugin"),
            PluginType.ASSISTANT => TB("Assistant plugin"),
            PluginType.CONFIGURATION => TB("Configuration plugin"),
            PluginType.THEME => TB("Theme plugin"),
            PluginType.MODEL => TB("Model plugin"),
            PluginType.TOOL => TB("Tool plugin"),

            _ => TB("Unknown plugin type"),
        };

        public string Directory => type switch
        {
            PluginType.LANGUAGE => "languages",
            PluginType.ASSISTANT => "assistants",
            PluginType.CONFIGURATION => "configurations",
            PluginType.THEME => "themes",
            PluginType.MODEL => "models",
            PluginType.TOOL => "tools",

            _ => "unknown",
        };

        /// <summary>
        /// Whether the plugin page lists the plugins of this type.
        /// </summary>
        /// <remarks>
        /// Tool plugins are a prototype. While their preview is switched off, the page shows none of
        /// them, so nobody can switch one on or consent to it. Nothing stored about them is touched:
        /// switching the preview on again brings back every plugin as it was.
        /// </remarks>
        /// <param name="settingsManager">The settings which say whether the preview is switched on.</param>
        public bool IsShownOnPluginPage(SettingsManager settingsManager) => type switch
        {
            PluginType.TOOL => PreviewFeatures.PRE_TOOL_PLUGINS_2026.IsEnabled(settingsManager),

            _ => true,
        };
    }
}