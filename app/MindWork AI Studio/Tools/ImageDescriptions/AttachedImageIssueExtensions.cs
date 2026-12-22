using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ImageDescriptions;

/// <summary>
/// Tells the user why the AI gets no attached images, and what helps.
/// </summary>
public static class AttachedImageIssueExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(AttachedImageIssueExtensions).Namespace, nameof(AttachedImageIssueExtensions));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(AttachedImageIssueExtensions).Namespace, nameof(AttachedImageIssueExtensions));

    /// <param name="issue">Why the AI gets no attached images.</param>
    extension(AttachedImageIssue issue)
    {
        /// <summary>
        /// The message for a request which goes to the AI without the attached images.
        /// </summary>
        public string MessageForRequest => issue switch
        {
            AttachedImageIssue.NONE => string.Empty,
            AttachedImageIssue.IMAGES_DISABLED => TB("The app settings let the AI get no images, so it answers without the attached ones."),
            AttachedImageIssue.MODEL_READS_NO_IMAGES => TB("The selected model accepts no images, so it answers without the attached ones."),
            _ => TA("None of your AI models accepts images and is trusted at least as much as the selected provider. So the AI answers without the attached images. In the settings, under 'AI Task: Image Description', you can choose a model which describes images.")
        };
    }
}