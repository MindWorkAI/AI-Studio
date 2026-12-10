using AIStudio.Settings;

namespace AIStudio.Chat;

/// <summary>
/// What the AI learns about an attachment besides its content.
/// </summary>
public static class FileAttachmentExtensions
{
    /// <param name="attachment">The attachment.</param>
    extension(FileAttachment attachment)
    {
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
        public string DescribeForAI() => attachment.DescribeForAI(SettingsManager.DataDirectory);

        /// <summary>
        /// Builds the lines which introduce the content of an attachment to the AI, see DescribeForAI().
        /// </summary>
        /// <param name="dataDirectory">The data directory, or null while it is not known yet.</param>
        /// <returns>The lines, without a line break at the end.</returns>
        internal string DescribeForAI(string? dataDirectory)
        {
            if (attachment is ManagedWebDocumentAttachment webDocument)
                return $"File name: {webDocument.FileName}\nLoaded by the AI from: {webDocument.SourceAddress}";

            if (AppFileLocation.Of(attachment.FilePath, dataDirectory) is AppFileLocation.OUTSIDE_DATA_DIRECTORY)
                return $"File path: {attachment.FilePath}";

            return attachment is ManagedTranscriptAttachment transcript
                ? $"File name: {transcript.FileName}\nTranscribed from: {transcript.OriginalFileName}"
                : $"File name: {attachment.FileName}";
        }
    }
}