using AIStudio.Tools.Databases.IndexStore;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

/// <summary>
/// One page of the folders of a mailbox which match what the model looks for.
/// </summary>
/// <param name="Folders">The folders of this page, ordered by path.</param>
/// <param name="MatchCount">How many folders match on all pages together.</param>
/// <param name="HasMore">Whether a further page holds more of them.</param>
internal sealed record MailFolderPage(IReadOnlyList<MailFolderRecord> Folders, int MatchCount, bool HasMore)
{
    /// <summary>
    /// The page of a mailbox whose folders cannot be told.
    /// </summary>
    public static readonly MailFolderPage EMPTY = new([], 0, false);
}