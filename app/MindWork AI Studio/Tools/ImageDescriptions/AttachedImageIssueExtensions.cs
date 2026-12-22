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
            _ => TA("AI Studio found no AI model which may describe the attached images, so the AI answers without them. Such a model has to accept images, and its provider has to be trusted at least as much as the one you selected. You can choose the model in the settings, under 'AI Task: Image Description'.")
        };

        /// <summary>
        /// Only the reason, for a place which says itself what that means there, e.g., that a file of a batch run fails.
        /// </summary>
        public string Reason => issue switch
        {
            AttachedImageIssue.NONE => string.Empty,
            AttachedImageIssue.IMAGES_DISABLED => TB("The app settings let the AI get no images."),
            AttachedImageIssue.MODEL_READS_NO_IMAGES => TB("The app settings send images to the AI themselves, but the selected model accepts none."),
            _ => TA("AI Studio found no AI model which may describe images. Such a model has to accept images, and its provider has to be trusted at least as much as the one you selected. You can choose the model in the settings, under 'AI Task: Image Description'.")
        };

        /// <summary>
        /// The message when the user attaches an image, with a placeholder for the name of its file.
        /// </summary>
        public string MessageForAttaching => issue switch
        {
            AttachedImageIssue.NONE => string.Empty,
            AttachedImageIssue.IMAGES_DISABLED => TB("The image '{0}' was not attached, because the app settings let the AI get no images."),
            AttachedImageIssue.MODEL_READS_NO_IMAGES => TA("The image '{0}' was not attached: The app settings send images to the AI themselves, but the selected model accepts none. Please select a model which accepts images."),
            _ => TA("The image '{0}' was not attached: AI Studio found no AI model which may describe it. Such a model has to accept images, and its provider has to be trusted at least as much as the one you selected. You can choose the model in the settings, under 'AI Task: Image Description'.")
        };
    }
}