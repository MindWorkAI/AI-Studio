namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// How a folder stands compared to a MailboxBaseline.
/// </summary>
internal enum MailFolderComparison
{
    /// <summary>
    /// Nothing changed which the server tells about.
    /// </summary>
    UNCHANGED,

    /// <summary>
    /// Something changed, or the folder is a new one.
    /// </summary>
    CHANGED,

    /// <summary>
    /// Somebody read a mail or marked one as unread, and the server does not tell which one. Finding out means to ask about every mail of the folder.
    /// </summary>
    ONLY_READ_STATUS_CHANGED,

    /// <summary>
    /// The server does not tell enough about the folder. Every run opens such a folder, whether something changed or not.
    /// </summary>
    UNKNOWN,
}