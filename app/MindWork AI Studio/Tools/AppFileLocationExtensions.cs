using AIStudio.Chat;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools;

/// <summary>
/// Tells where a file lies and names a folder of AI Studio for the user, see AppFileLocation.
/// </summary>
public static class AppFileLocationExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(AppFileLocationExtensions).Namespace, nameof(AppFileLocationExtensions));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(AppFileLocationExtensions).Namespace, nameof(AppFileLocationExtensions));

    /// <param name="location">The location.</param>
    extension(AppFileLocation location)
    {
        /// <summary>
        /// The name of the folder for the user, or null for a folder of the user, which its path names best.
        /// </summary>
        public string? Label => location switch
        {
            AppFileLocation.CHAT_TRANSCRIPTS => TA("Transcripts saved with your chat"),
            AppFileLocation.CHAT_WEB_DOCUMENTS => TA("Documents from the web saved with your chat"),
            AppFileLocation.TEMPORARY_FOLDER => TB("Temporary folder of AI Studio"),
            AppFileLocation.PLUGIN_FOLDER => TB("Files of a plugin"),
            AppFileLocation.DATA_DIRECTORY => TB("Data folder of AI Studio"),
            _ => null,
        };

        /// <summary>
        /// Tells where a file lies.
        /// </summary>
        /// <remarks>
        /// The folders of a chat follow the structure ManagedAttachment.TryDeleteOwnedFile deletes from, without
        /// asking which chat owns the file: the example conversation of a chat template may name a transcript in the
        /// folder of the chat it came from, which is still a transcript of a chat.
        /// </remarks>
        /// <param name="path">The absolute path of the file.</param>
        /// <param name="dataDirectory">The data directory, or null while it is not known yet.</param>
        /// <returns>The location of the file.</returns>
        public static AppFileLocation Of(string path, string? dataDirectory)
        {
            // A path below the data directory comes back relative, every other one as it was:
            var stored = DataDirectoryRelativePathConverter.ToStored(path, dataDirectory);
            if (stored == path)
                return AppFileLocation.OUTSIDE_DATA_DIRECTORY;

            var segments = stored.Split('/');
            return segments switch
            {
                [TemporaryFiles.FOLDER_NAME, ..] => AppFileLocation.TEMPORARY_FOLDER,
                ["plugins", ..] => AppFileLocation.PLUGIN_FOLDER,
                ["tempChats", _, ManagedAttachment.ATTACHMENTS_FOLDER, var kindFolder, _] => OfChatAttachment(kindFolder),
                ["workspaces", _, _, ManagedAttachment.ATTACHMENTS_FOLDER, var kindFolder, _] => OfChatAttachment(kindFolder),
                _ => AppFileLocation.DATA_DIRECTORY,
            };
        }
    }

    /// <summary>Tells which attachments of a chat a folder holds.</summary>
    /// <param name="kindFolder">The folder within the attachments folder of the chat.</param>
    /// <returns>The location, or DATA_DIRECTORY for a folder of no known kind.</returns>
    private static AppFileLocation OfChatAttachment(string kindFolder) => kindFolder switch
    {
        ManagedTranscriptAttachment.TRANSCRIPTS_FOLDER => AppFileLocation.CHAT_TRANSCRIPTS,
        ManagedWebDocumentAttachment.WEB_DOCUMENTS_FOLDER => AppFileLocation.CHAT_WEB_DOCUMENTS,
        _ => AppFileLocation.DATA_DIRECTORY,
    };
}