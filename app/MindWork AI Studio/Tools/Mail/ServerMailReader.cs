using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Services.Indexing;

using MailKit;
using MailKit.Net.Imap;

namespace AIStudio.Tools.Mail;

/// <summary>
/// Reads a single mail from its server, over a borrowed connection.
/// </summary>
/// <remarks>
/// Nothing here changes the mailbox: the folders are opened read-only, and the parts of a mail are
/// fetched without marking it as read, cf. ImapMailboxConnector.
/// </remarks>
public static class ServerMailReader
{
    /// <summary>
    /// Finds a mail at one of the places the index knows, and leaves its folder open.
    /// </summary>
    /// <remarks>
    /// The number of a mail (UID) says nothing by itself: the server may have numbered the folder anew
    /// since (UIDVALIDITY), and then it belongs to another mail. So a mail counts as found only when it
    /// has the same key as in the index.
    /// </remarks>
    /// <param name="lease">The borrowed connection.</param>
    /// <param name="mailboxId">The id of the mailbox.</param>
    /// <param name="mailId">The id of the mail.</param>
    /// <param name="locations">Where the mail lies as far as the index knows.</param>
    /// <param name="folders">The folders of the mailbox as the index knows them.</param>
    /// <returns>The mail, or null when it is at none of these places.</returns>
    /// <exception cref="MailboxConnectionException">The connection failed.</exception>
    /// <exception cref="OperationCanceledException">The caller lost interest, or the lease ended.</exception>
    public static async Task<IMessageSummary?> FindAsync(MailboxLease lease, string mailboxId, string mailId, IReadOnlyList<MailLocationRecord> locations, IReadOnlyList<MailFolderRecord> folders)
    {
        foreach (var location in locations)
        {
            lease.ThrowIfStopped();
            if (folders.FirstOrDefault(folder => folder.Path == location.FolderPath) is not { } knownFolder)
                continue;

            if (await TryOpenFolderAsync(lease, knownFolder.Path) is not { } state || state.UidValidity != knownFolder.UidValidity)
                continue;

            lease.ThrowIfStopped();
            var summaries = await lease.Connector.FetchSummariesAsync([location.Uid], lease.CommandToken);
            if (summaries.FirstOrDefault(summary => IsMail(summary, mailboxId, mailId)) is { } found)
                return found;
        }

        return null;
    }

    /// <summary>
    /// Finds a mail as FindAsync does, and reads its text parts.
    /// </summary>
    /// <param name="lease">The borrowed connection.</param>
    /// <param name="mailboxId">The id of the mailbox.</param>
    /// <param name="mailId">The id of the mail.</param>
    /// <param name="locations">Where the mail lies as far as the index knows.</param>
    /// <param name="folders">The folders of the mailbox as the index knows them.</param>
    /// <returns>The mail, or null when it is at none of these places.</returns>
    /// <exception cref="MailboxConnectionException">The connection failed.</exception>
    /// <exception cref="OperationCanceledException">The caller lost interest, or the lease ended.</exception>
    public static async Task<ServerMail?> ReadAsync(MailboxLease lease, string mailboxId, string mailId, IReadOnlyList<MailLocationRecord> locations, IReadOnlyList<MailFolderRecord> folders)
    {
        if (await FindAsync(lease, mailboxId, mailId, locations, folders) is not { } summary)
            return null;

        if (MailEncryptionDetection.Detect(summary.Body) is not MailEncryptionKind.NONE)
            return new(summary, null);

        lease.ThrowIfStopped();
        return new(summary, await lease.Connector.FetchTextPartsAsync(summary, lease.CommandToken));
    }

    /// <summary>
    /// Opens a folder, unless the server refuses that, e.g., since the folder was deleted or renamed.
    /// </summary>
    /// <remarks>
    /// The connection goes on working after such a refusal, so the mail may still be found elsewhere.
    /// </remarks>
    private static async Task<MailFolderState?> TryOpenFolderAsync(MailboxLease lease, string folderPath)
    {
        try
        {
            return await lease.Connector.OpenFolderAsync(folderPath, lease.CommandToken);
        }
        catch (MailboxConnectionException e) when (e.InnerException is FolderNotFoundException or ImapCommandException)
        {
            return null;
        }
    }

    private static bool IsMail(IMessageSummary summary, string mailboxId, string mailId) =>
        MailSummaryReader.ReadHeaders(summary) is not null &&
        IndexedDocumentIds.CreateParentId(mailboxId, MailContentKey.Create(MailSummaryReader.ReadIdentity(summary))) == mailId;
}