using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem;

public static class ToolEffectExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ToolEffectExtensions).Namespace, nameof(ToolEffectExtensions));

    /// <param name="effect">What a tool does to the data it reaches.</param>
    extension(ToolEffect effect)
    {
        /// <summary>
        /// What the tool does to the data it reaches, as users read it.
        /// </summary>
        public string Name => effect switch
        {
            ToolEffect.READ => TB("Only reads data"),
            ToolEffect.WRITE => TB("May change or delete data"),

            _ => TB("It is unknown what the tool does to data"),
        };
    }
}