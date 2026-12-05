namespace AIStudio.Assistants.BeyondFactsLab;

public static class BflStoryActivityExtensions
{
    private static string TB(string fallbackEN) => Tools.PluginSystem.I18N.I.T(fallbackEN, typeof(BflStoryActivityExtensions).Namespace, nameof(BflStoryActivityExtensions));

    /// <param name="activity">What the window does right now.</param>
    extension(BflStoryActivity activity)
    {
        /// <summary>
        /// Gets what the window shows while it does this.
        /// </summary>
        public string ProgressText => activity switch
        {
            BflStoryActivity.SUGGESTING_PERSPECTIVE => TB("The lab suggests a perspective"),
            BflStoryActivity.SEARCHING_LITERATURE => TB("The lab searches the web for a published text from this perspective"),
            BflStoryActivity.WRITING_SCENE => TB("The lab writes a fictional scene from this perspective"),

            _ => string.Empty,
        };
    }
}