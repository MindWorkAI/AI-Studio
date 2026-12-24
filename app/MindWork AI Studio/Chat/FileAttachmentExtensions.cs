using AIStudio.Settings;
using AIStudio.Tools.Security;

namespace AIStudio.Chat;

/// <summary>
/// What the AI learns about an attachment besides its content.
/// </summary>
/// <remarks>
/// The texts still have to pass the prompt injection filter, see PromptInjectionGuardService.SanitizeNamesAsync.
/// </remarks>
public static class FileAttachmentExtensions
{
    /// <param name="attachment">The attachment.</param>
    extension(FileAttachment attachment)
    {
        /// <summary>
        /// Whom the user reads about when the filter removed something from the name of an attachment.
        /// </summary>
        private PromptInjectionSource NameSource => PromptInjectionSource.FileName(attachment.FilePath);

        /// <summary>
        /// Builds the bare name of an attachment for the AI.
        /// </summary>
        /// <returns>The name.</returns>
        public TextWithNames NameForAI() => new(attachment.NameSource, "{0}", attachment.FileName);

        /// <summary>
        /// Builds the bare path of an attachment for the AI.
        /// </summary>
        /// <returns>The path.</returns>
        public TextWithNames PathForAI() => new(attachment.NameSource, "{0}", attachment.FilePath);

        /// <summary>
        /// Builds the name of an attachment for the AI, with what kind of file it is.
        /// </summary>
        /// <remarks>
        /// For a list of files whose content stands elsewhere, or nowhere.
        /// </remarks>
        /// <returns>The name and the kind.</returns>
        public TextWithNames NameWithKindForAI() => attachment switch
        {
            ManagedTranscriptAttachment transcript => new(attachment.NameSource, "{0} (transcript)", transcript.OriginalFileName),
            ManagedWebDocumentAttachment webDocument => new(attachment.NameSource, "{0} (loaded by the AI from {1})", webDocument.FileName, webDocument.SourceAddress),
            { Type: FileAttachmentType.IMAGE } => new(attachment.NameSource, "{0} (image)", attachment.FileName),
            { Type: FileAttachmentType.AUDIO } => new(attachment.NameSource, "{0} (audio)", attachment.FileName),

            _ => attachment.NameForAI(),
        };

        /// <summary>
        /// Builds the lines which introduce the content of an attachment to the AI.
        /// </summary>
        /// <remarks>
        /// A file of the user goes with its path, which may tell the AI something, such as the project it belongs to.
        /// A file which AI Studio keeps in its data directory, such as a transcript, goes with its name only: its path
        /// tells the AI nothing but the user name of the system. Where the file lies decides, not its type, since the
        /// example conversation of a chat template names a transcript as an ordinary attachment, see
        /// ContentBlock.CloneApartFromChat. Every place which sends the content of attachments to the AI starts with
        /// these lines, the chat as well as the assistants.
        /// </remarks>
        /// <returns>The lines, without a line break at the end.</returns>
        public TextWithNames DescribeForAI() => attachment.DescribeForAI(SettingsManager.DataDirectory);

        /// <summary>
        /// Builds the lines which introduce the content of an attachment to the AI, see DescribeForAI().
        /// </summary>
        /// <param name="dataDirectory">The data directory, or null while it is not known yet.</param>
        /// <returns>The lines, without a line break at the end.</returns>
        internal TextWithNames DescribeForAI(string? dataDirectory)
        {
            if (attachment is ManagedWebDocumentAttachment webDocument)
                return new(attachment.NameSource, "File name: {0}\nLoaded by the AI from: {1}", webDocument.FileName, webDocument.SourceAddress);

            if (AppFileLocation.Of(attachment.FilePath, dataDirectory) is AppFileLocation.OUTSIDE_DATA_DIRECTORY)
                return new(attachment.NameSource, "File path: {0}", attachment.FilePath);

            return attachment is ManagedTranscriptAttachment transcript
                ? new(attachment.NameSource, "File name: {0}\nTranscribed from: {1}", transcript.FileName, transcript.OriginalFileName)
                : new(attachment.NameSource, "File name: {0}", attachment.FileName);
        }
    }
}