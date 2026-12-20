namespace AIStudio.Assistants.BeyondFactsLab;

public static class BflStoryKindExtensions
{
    private static string TB(string fallbackEN) => Tools.PluginSystem.I18N.I.T(fallbackEN, typeof(BflStoryKindExtensions).Namespace, nameof(BflStoryKindExtensions));

    /// <param name="kind">What the story is.</param>
    extension(BflStoryKind kind)
    {
        /// <summary>
        /// Gets the label which marks a story of this kind wherever the person reads it.
        /// </summary>
        public string Label => kind switch
        {
            BflStoryKind.LITERATURE => TB("Summary of a published text"),

            _ => TB("Fictional, AI-generated scene"),
        };

        /// <summary>
        /// Gets the symbol of a story of this kind.
        /// </summary>
        public string Icon => kind switch
        {
            BflStoryKind.LITERATURE => AppIcons.LITERATURE,

            _ => AppIcons.FICTIONAL_SCENE,
        };
    }
}