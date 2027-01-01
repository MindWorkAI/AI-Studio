using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// Gives a folder another name, in the same place.
/// </summary>
/// <remarks>
/// The folders inside it get another path along with it. The indexes of all mailboxes of the account follow before
/// any of them is synced again, and so does the journal, or nobody could undo an earlier change of its mails.
/// </remarks>
/// <param name="journal">The journal of the changes.</param>
/// <param name="folderPath">The full path of the folder.</param>
/// <param name="newName">The new name, without the path.</param>
/// <param name="logger">The log. It never learns the name of a folder.</param>
internal sealed class MailFolderRenaming(ProvenanceStoreClient journal, string folderPath, string newName, ILogger logger) : MailFolderChange
{
    /// <summary>
    /// The folder as it was before the command.
    /// </summary>
    private MailServerFolder? folder;

    protected override MailboxChangeStatus? FindObstacle(MailboxChangeLease lease, IReadOnlyList<MailServerFolder> serverFolders)
    {
        this.folder = serverFolders.FirstOrDefault(otherFolder => otherFolder.FullName == folderPath);
        return MailFolderChangeRules.FindRenamingObstacle(folderPath, newName, serverFolders, lease.Mailbox.RootFolder, lease.Account);
    }

    protected override Task SendAsync(MailboxChangeLease lease) => lease.Connector.RenameFolderAsync(folderPath, newName, lease.CommandToken);

    /// <inheritdoc />
    /// <remarks>
    /// Nobody had the new name before the command. So when the old one is gone and the new one is there, this is the folder.
    /// Anything else in between is left to the next sync, which trusts only the server.<br/><br/>
    /// A sync follows in any case, since a server may number the mails of a renamed folder anew.
    /// </remarks>
    protected override async Task SettleAsync(MailboxChangeLease lease, IReadOnlyList<MailServerFolder> serverFolders, MailboxChangeStatus statusWithoutChange)
    {
        var otherFolders = serverFolders.Where(otherFolder => otherFolder.FullName != folderPath).ToList();
        var isOldNameGone = otherFolders.Count == serverFolders.Count;
        var renamedFolder = MailFolderChangeRules.FindNamed(this.folder!.ParentFullName, newName, otherFolders);
        if (renamedFolder is null && !isOldNameGone)
        {
            this.Outcome = new(statusWithoutChange);
            return;
        }

        var mailboxIds = lease.Account.OtherMailboxIds.Prepend(lease.Mailbox.Id).ToList();
        this.MailboxIdsToSync = mailboxIds;
        if (renamedFolder is null || !isOldNameGone)
        {
            this.Outcome = new(MailboxChangeStatus.FOLDER_UNCERTAIN, IsIndexBehind: true);
            return;
        }

        this.Outcome = new(MailboxChangeStatus.DONE, renamedFolder.FullName, true, LostEarlierChanges: true);
        var rename = new MailFolderRename(folderPath, renamedFolder.FullName, this.folder.DirectorySeparator);
        if (await this.FollowAsync("index", () => lease.IndexStore.RenameMailFolderAsync(mailboxIds, rename, CancellationToken.None)))
            this.Outcome = this.Outcome with { IsIndexBehind = false };

        if (await this.FollowAsync("journal", () => journal.RenameMailFolderAsync(mailboxIds, rename, CancellationToken.None)))
            this.Outcome = this.Outcome with { LostEarlierChanges = false };

        await lease.Connector.RenameSubscriptionsAsync(rename, lease.CommandToken);
    }

    /// <summary>
    /// Lets a database follow. The folder has its new name already, so a failure there must not keep the other one from following.
    /// </summary>
    /// <param name="databaseName">What to call the database in the log.</param>
    /// <param name="followAsync">Changes the database.</param>
    /// <returns>Whether that worked.</returns>
    private async Task<bool> FollowAsync(string databaseName, Func<Task> followAsync)
    {
        try
        {
            await followAsync();
            return true;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "A mail folder got another name, but the {DatabaseName} could not follow.", databaseName);
            return false;
        }
    }
}