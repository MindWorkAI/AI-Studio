using System.Text;

using AIStudio.Settings;

namespace AIStudio.Chat;

/// <summary>
/// An attachment whose file AI Studio made for a chat and keeps itself, such as the transcript of a media file.
/// </summary>
/// <remarks>
/// The file waits in a folder of its own below the temporary folder of AI Studio, see TemporaryFiles, until its chat
/// is stored, and then lives in the attachments folder of the chat, in the folder of its kind. The chat owns the file:
/// removing the attachment, its message, or the chat deletes the file as well, and copying the chat copies it.
/// Kinds of managed attachments are documents, whose text AI Studio either wrote itself or read.
/// </remarks>
/// <param name="FileName">The name of the file, including extension.</param>
/// <param name="FilePath">The path of the file, staged or in the folder of its chat.</param>
/// <param name="FileSizeBytes">The size of the file in bytes.</param>
public abstract record ManagedAttachment(string FileName, string FilePath, long FileSizeBytes)
    : FileAttachment(FileAttachmentType.DOCUMENT, FileName, FilePath, FileSizeBytes)
{
    /// <summary>The folder within a chat directory which holds the attachments AI Studio made for the chat.</summary>
    internal const string ATTACHMENTS_FOLDER = "attachments";

    /// <summary>
    /// Whether the file still waits in the temporary folder of AI Studio for its chat to be stored.
    /// </summary>
    public abstract bool IsStaged { get; init; }

    /// <summary>
    /// The folder within the attachments folder of a chat which holds the attachments of this kind.
    /// </summary>
    protected abstract string KindFolder { get; }

    /// <inheritdoc />
    public abstract override ManagedAttachment Normalize();

    /// <inheritdoc />
    public abstract override ManagedAttachment WithFilePath(string filePath);

    /// <summary>Gets the directory which holds the attachments of this kind in a chat.</summary>
    /// <param name="chatDirectory">The directory of the chat.</param>
    /// <returns>The directory, which may not exist yet.</returns>
    public string GetDirectoryIn(string chatDirectory) => GetDirectory(chatDirectory, this.KindFolder);

    /// <summary>Gets the directory which holds the attachments of one kind in a chat.</summary>
    /// <param name="chatDirectory">The directory of the chat.</param>
    /// <param name="kindFolder">The folder of the kind, see KindFolder.</param>
    /// <returns>The directory, which may not exist yet.</returns>
    protected static string GetDirectory(string chatDirectory, string kindFolder) => Path.Combine(chatDirectory, ATTACHMENTS_FOLDER, kindFolder);

    /// <summary>
    /// The same attachment for its file at a place in the folder of its chat, e.g. after storing the chat moved the
    /// file there, or copying the chat copied it.
    /// </summary>
    /// <remarks>
    /// The file at the new place has a state of its own, so the attachment notes none: a stored text stays what it is.
    /// </remarks>
    /// <param name="filePath">The path of the file in the folder of its chat.</param>
    /// <returns>The attachment, owned by its chat, with the name and the size of the file at that path.</returns>
    internal ManagedAttachment KeptAt(string filePath) => this.WithFilePath(filePath) with
    {
        FileName = Path.GetFileName(filePath),
        FileSizeBytes = File.Exists(filePath) ? new FileInfo(filePath).Length : this.FileSizeBytes,
        IsStaged = false,
        Version = null,
    };

    /// <summary>Deletes a file only when its canonical path has an exact managed structure.</summary>
    /// <remarks>
    /// The structures are the folder of the file below the temporary folder of AI Studio, and the folder of its kind
    /// in the attachments folder of the given chat. A file in the folder of another chat stays: a message which
    /// came from elsewhere, such as the example conversation of a chat template, may still name the file of the
    /// chat it came from, which deleting would take away from that chat.
    /// </remarks>
    /// <param name="attachment">Candidate managed attachment.</param>
    /// <param name="owningChatId">The chat which owns the attachment, or null when no chat does: then only a staged file is deleted.</param>
    /// <returns>Whether an owned file was deleted.</returns>
    public static bool TryDeleteOwnedFile(FileAttachment attachment, Guid? owningChatId)
    {
        if (attachment is not ManagedAttachment managed || !File.Exists(managed.FilePath))
            return false;

        var fileInfo = new FileInfo(managed.FilePath);
        var fullFilePath = Path.GetFullPath(fileInfo.FullName);
        var fullDataRoot = Path.GetFullPath(SettingsManager.DataDirectory!);
        var relative = Path.GetRelativePath(fullDataRoot, fullFilePath);

        if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith($"..{Path.DirectorySeparatorChar}", PathTools.COMPARISON))
            return false;

        if (fileInfo.LinkTarget is not null || HasLinkedDirectory(fileInfo.Directory, fullDataRoot))
            return false;

        var kindFolder = managed.KindFolder;
        var segments = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var isStaging = segments is [TemporaryFiles.FOLDER_NAME, _, _]
                        && Guid.TryParseExact(segments[1], "N", out _)
                        && !string.IsNullOrWhiteSpace(segments[2]);

        var isTemporaryChatAttachment = segments is ["tempChats", _, ATTACHMENTS_FOLDER, _, _]
                                        && segments[3] == kindFolder
                                        && IsChat(segments[1], owningChatId);

        var isWorkspaceChatAttachment = segments is ["workspaces", _, _, ATTACHMENTS_FOLDER, _, _]
                                        && segments[4] == kindFolder
                                        && Guid.TryParse(segments[1], out _)
                                        && IsChat(segments[2], owningChatId);

        if (!isStaging && !isTemporaryChatAttachment && !isWorkspaceChatAttachment)
            return false;

        File.Delete(fullFilePath);
        var parent = Path.GetDirectoryName(fullFilePath);
        if (isStaging && parent is not null && Directory.Exists(parent) && !Directory.EnumerateFileSystemEntries(parent).Any())
            Directory.Delete(parent);

        return true;
    }

    /// <summary>Whether a folder name is the ID of the given chat.</summary>
    private static bool IsChat(string folderName, Guid? chatId) => chatId is { } expected && Guid.TryParse(folderName, out var folderChatId) && folderChatId == expected;

    /// <summary>Normalizes a stem for the name of a file using Unicode scalar values and cross-platform rules.</summary>
    /// <param name="stem">The stem, such as the name of a media file without its extension, or the title of a document.</param>
    /// <param name="fallback">The stem when nothing of the given one remains.</param>
    /// <returns>A non-empty stem containing at most 80 Unicode text characters.</returns>
    internal static string NormalizeStem(string stem, string fallback)
    {
        var normalized = new StringBuilder();
        
        var textCharacters = 0;
        foreach (var rune in stem.Normalize(NormalizationForm.FormC).EnumerateRunes())
        {
            if (textCharacters == 80)
                break;
            
            var replacement = Rune.IsControl(rune) || rune.Value is '/' or '\\' or '<' or '>' or ':' or '"' or '|' or '?' or '*'
                ? new Rune('-')
                : rune;
            
            normalized.Append(replacement);
            textCharacters++;
        }

        var result = normalized.ToString().Trim(' ', '.', '-');
        return string.IsNullOrWhiteSpace(result) ? fallback : result;
    }

    /// <summary>Rejects paths traversing any symbolic-link or junction directory below the data root.</summary>
    private static bool HasLinkedDirectory(DirectoryInfo? directory, string fullDataRoot)
    {
        while (directory is not null && !string.Equals(Path.GetFullPath(directory.FullName), fullDataRoot, PathTools.COMPARISON))
        {
            if (directory.LinkTarget is not null)
                return true;

            directory = directory.Parent;
        }

        return directory is null;
    }
}