using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;

namespace AIStudio.Tools.Mail;

/// <remarks>
/// Whatever changes a mail on the server. No mail is ever deleted here: the only mails which are
/// removed from a folder are those the server just put into another one, each by its UID. The command
/// without UIDs (EXPUNGE), and closing a folder in the way which implies it (CLOSE), would also remove
/// what somebody else marked in another mail program, so neither is ever sent.<br/><br/>
/// When a command fails, nobody knows whether the server carried it out: the connection may have broken
/// before the command arrived or before the answer did. So never repeat one, but look how the folders
/// stand.
/// </remarks>
public sealed partial class ImapMailboxConnector
{
    /// <summary>
    /// Whether the server can move single mails without touching any other one (UIDPLUS).
    /// </summary>
    /// <remarks>
    /// Without UIDPLUS, a server cannot remove just the mails which were copied, and does not tell where
    /// a mail went. One which offers MOVE alone is not trusted with it either: the IMAP client would
    /// name the mails by their positions there, and those shift when somebody else removes a mail.
    /// </remarks>
    public bool MovesMailsSafely => this.client.Capabilities.Contains(ImapCapability.UidPlus);

    /// <summary>
    /// Opens a folder to change its mails, and reads how it stands.
    /// </summary>
    /// <remarks>
    /// The other methods for the open folder work in it as well. Reading there still marks no mail as
    /// read, since the text of a mail is always fetched without that (BODY.PEEK).
    /// </remarks>
    /// <param name="folderPath">The full path of the folder.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>How the folder stands, and what can be changed there.</returns>
    /// <exception cref="MailboxConnectionException">The server could not open the folder.</exception>
    public async Task<MailFolderForChanges> OpenFolderForChangesAsync(string folderPath, CancellationToken token)
    {
        try
        {
            var folder = await this.client.GetFolderAsync(folderPath, token);
            var isWritable = await folder.OpenAsync(FolderAccess.ReadWrite, token) is FolderAccess.ReadWrite;
            this.openFolder = folder;

            return new(
                this.ReadState(folder),
                isWritable && folder.PermanentFlags.HasFlag(MessageFlags.Seen),
                isWritable && folder.PermanentFlags.HasFlag(MessageFlags.Flagged),
                isWritable && this.MovesMailsSafely && (this.MovesMailsInOneStep || folder.PermanentFlags.HasFlag(MessageFlags.Deleted)));
        }
        catch (Exception e) when (Classify(e, token) is { } failure)
        {
            throw new MailboxConnectionException(failure, $"Opening a folder for changes failed: {failure}.", e);
        }
    }

    /// <summary>
    /// Marks mails of the open folder as read or unread, and flags them or takes the flag away.
    /// </summary>
    /// <remarks>
    /// Every other flag stays as it is. The server need not tell when it changed nothing, so read the
    /// flags again afterward, cf. FetchFlagsAsync.
    /// </remarks>
    /// <param name="uids">The UIDs of the mails.</param>
    /// <param name="isSeen">Whether they count as read from now on, or null to leave that as it is.</param>
    /// <param name="isFlagged">Whether they are flagged from now on, or null to leave that as it is.</param>
    /// <param name="token">The cancellation token.</param>
    /// <exception cref="MailboxConnectionException">The server did not confirm the change. It may have changed the mails all the same.</exception>
    public async Task SetFlagsAsync(IReadOnlyCollection<long> uids, bool? isSeen, bool? isFlagged, CancellationToken token)
    {
        var flagsToAdd = (isSeen is true ? MessageFlags.Seen : MessageFlags.None) | (isFlagged is true ? MessageFlags.Flagged : MessageFlags.None);
        var flagsToRemove = (isSeen is false ? MessageFlags.Seen : MessageFlags.None) | (isFlagged is false ? MessageFlags.Flagged : MessageFlags.None);
        if (uids.Count is 0)
            return;

        var folder = this.GetOpenFolder();
        var uidSet = ToUidSet(uids);
        try
        {
            if (flagsToAdd is not MessageFlags.None)
                await folder.StoreAsync(uidSet, new StoreFlagsRequest(StoreAction.Add, flagsToAdd) { Silent = true }, token);

            if (flagsToRemove is not MessageFlags.None)
                await folder.StoreAsync(uidSet, new StoreFlagsRequest(StoreAction.Remove, flagsToRemove) { Silent = true }, token);
        }
        catch (Exception e) when (Classify(e, token) is { } failure)
        {
            throw new MailboxConnectionException(failure, $"Changing the flags of mails failed: {failure}.", e);
        }
    }

    /// <summary>
    /// Moves mails of the open folder into another one.
    /// </summary>
    /// <remarks>
    /// A server with MOVE does so in a single step. For any other, the mails are copied first, and then
    /// exactly those are removed of which the server confirmed the copy, cf. RemoveCopiedMailsAsync. A
    /// mail whose copy it did not confirm stays where it is.
    /// </remarks>
    /// <param name="uids">The UIDs of the mails.</param>
    /// <param name="targetFolderPath">The full path of the folder to move them into.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>Where the mails went, as far as the server told it.</returns>
    /// <exception cref="InvalidOperationException">The server cannot move single mails safely, cf. MovesMailsSafely.</exception>
    /// <exception cref="MailboxConnectionException">The server did not confirm the move. It may have moved the mails all the same, or only copied them.</exception>
    public async Task<MailMoveResult> MoveMailsAsync(IReadOnlyCollection<long> uids, string targetFolderPath, CancellationToken token)
    {
        if (!this.MovesMailsSafely)
            throw new InvalidOperationException("The IMAP server cannot move single mails safely.");

        if (uids.Count is 0)
            return new(new Dictionary<long, long>(), null);

        var folder = this.GetOpenFolder();
        var uidSet = ToUidSet(uids);
        try
        {
            var targetFolder = await this.client.GetFolderAsync(targetFolderPath, token);
            if (this.MovesMailsInOneStep)
                return ToMoveResult(await folder.MoveToAsync(uidSet, new MoveRequest(targetFolder), token));

            var result = ToMoveResult(await folder.CopyToAsync(uidSet, new CopyRequest(targetFolder), token));
            await this.RemoveCopiedMailsAsync(result.NewUids.Keys.ToList(), token);
            return result;
        }
        catch (Exception e) when (Classify(e, token) is { } failure)
        {
            throw new MailboxConnectionException(failure, $"Moving mails failed: {failure}.", e);
        }
    }

    /// <summary>
    /// Removes mails from the open folder which lie in another one by now, to complete a move which broke off.
    /// </summary>
    /// <remarks>
    /// This is the one place where mails are removed from a folder. Call it only for mails whose copy was
    /// found in the other folder. The server gets the UIDs with both commands, so it leaves alone what
    /// somebody else marked for deletion in the same folder.
    /// </remarks>
    /// <param name="uids">The UIDs of the mails.</param>
    /// <param name="token">The cancellation token.</param>
    /// <exception cref="InvalidOperationException">The server cannot remove single mails, cf. MovesMailsSafely.</exception>
    /// <exception cref="MailboxConnectionException">The server did not confirm it. The mails may be gone all the same.</exception>
    public async Task RemoveCopiedMailsAsync(IReadOnlyCollection<long> uids, CancellationToken token)
    {
        // Without UIDPLUS, the IMAP client would remove every mail of the folder which is marked for deletion:
        if (!this.MovesMailsSafely)
            throw new InvalidOperationException("The IMAP server cannot remove single mails.");

        if (uids.Count is 0)
            return;

        var folder = this.GetOpenFolder();
        var uidSet = ToUidSet(uids);
        try
        {
            await folder.StoreAsync(uidSet, new StoreFlagsRequest(StoreAction.Add, MessageFlags.Deleted) { Silent = true }, token);
            await folder.ExpungeAsync(uidSet, token);
        }
        catch (Exception e) when (Classify(e, token) is { } failure)
        {
            throw new MailboxConnectionException(failure, $"Removing copied mails failed: {failure}.", e);
        }
    }

    /// <summary>
    /// Takes the mark for deletion from mails of the open folder, which a move left there when it broke off.
    /// </summary>
    /// <param name="uids">The UIDs of the mails.</param>
    /// <param name="token">The cancellation token.</param>
    /// <exception cref="MailboxConnectionException">The server did not confirm it.</exception>
    public async Task KeepMailsAsync(IReadOnlyCollection<long> uids, CancellationToken token)
    {
        if (uids.Count is 0)
            return;

        try
        {
            await this.GetOpenFolder().StoreAsync(ToUidSet(uids), new StoreFlagsRequest(StoreAction.Remove, MessageFlags.Deleted) { Silent = true }, token);
        }
        catch (Exception e) when (Classify(e, token) is { } failure)
        {
            throw new MailboxConnectionException(failure, $"Keeping mails failed: {failure}.", e);
        }
    }

    /// <summary>
    /// Whether the server moves mails in a single step (MOVE), so that a connection which breaks leaves no mail in both folders.
    /// </summary>
    private bool MovesMailsInOneStep => this.client.Capabilities.Contains(ImapCapability.Move);

    private static MailMoveResult ToMoveResult(UniqueIdMap map) => new(
        map.ToDictionary(pair => (long)pair.Key.Id, pair => (long)pair.Value.Id),
        map.Destination.Count > 0 && map.Destination[0].Validity > 0 ? map.Destination[0].Validity : null);

    private static UniqueIdSet ToUidSet(IEnumerable<long> uids) => new(uids.Order().Select(uid => new UniqueId((uint)uid)), SortOrder.Ascending);
}