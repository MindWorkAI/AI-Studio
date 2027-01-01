using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// Creates a folder.
/// </summary>
/// <param name="parentFolderPath">The full path of the folder to create it in, or null for the root folder of the mailbox.</param>
/// <param name="name">The name of the new folder.</param>
internal sealed class MailFolderCreation(string? parentFolderPath, string name) : MailFolderChange
{
    private string? createdFolderPath;

    protected override MailboxChangeStatus? FindObstacle(MailboxChangeLease lease, IReadOnlyList<MailServerFolder> serverFolders) =>
        MailFolderChangeRules.FindCreationObstacle(this.GetParentFolderPath(lease), lease.Connector.TopLevelFolderPath, name, serverFolders, lease.Mailbox.RootFolder, lease.Account);

    protected override async Task SendAsync(MailboxChangeLease lease) =>
        this.createdFolderPath = (await lease.Connector.CreateFolderAsync(this.GetParentFolderPath(lease), name, lease.CommandToken)).FullName;

    /// <inheritdoc />
    /// <remarks>
    /// There was no folder of this name before the command, so the one which is there now is the new one.
    /// </remarks>
    protected override async Task SettleAsync(MailboxChangeLease lease, IReadOnlyList<MailServerFolder> serverFolders, MailboxChangeStatus statusWithoutChange)
    {
        var parentPath = this.GetParentFolderPath(lease) is { Length: > 0 } path ? path : lease.Connector.TopLevelFolderPath;
        var folder = MailFolderChangeRules.FindNamed(parentPath, name, serverFolders) ?? serverFolders.FirstOrDefault(otherFolder => otherFolder.FullName == this.createdFolderPath);
        if (folder is null)
        {
            this.Outcome = new(statusWithoutChange);
            return;
        }

        this.Outcome = new(MailboxChangeStatus.DONE, folder.FullName, true);
        this.MailboxIdsToSync = [lease.Mailbox.Id];
        if (!await AddToIndexAsync(lease, folder, serverFolders))
            return;

        this.Outcome = this.Outcome with { IsIndexBehind = false };
        this.MailboxIdsToSync = [];
    }

    private string GetParentFolderPath(MailboxChangeLease lease) => parentFolderPath ?? lease.Mailbox.RootFolder;

    /// <summary>
    /// Adds the folder to the index, so that the AI finds it right away and can move mails there.
    /// </summary>
    /// <remarks>
    /// A folder the index knows already had the same name once and is gone from the server. Its mails belong to other UIDs,
    /// which only a sync sorts out.
    /// </remarks>
    /// <returns>False when the next sync has to do it.</returns>
    private static async Task<bool> AddToIndexAsync(MailboxChangeLease lease, MailServerFolder folder, IReadOnlyList<MailServerFolder> serverFolders)
    {
        if (!MailFolderSelection.Select(serverFolders, lease.Mailbox.RootFolder, false, lease.Account.DeletionFolders).Folders.Contains(folder))
            return false;

        if ((await lease.IndexStore.GetMailFoldersAsync(lease.Mailbox.Id, CancellationToken.None)).Any(storedFolder => storedFolder.Path == folder.FullName))
            return false;

        if (await lease.Connector.GetFolderStateAsync(folder.FullName, lease.CommandToken) is not { } state)
            return false;

        // There is nothing to read in an empty folder, so the index holds all of it:
        var storedState = new MailFolderRecord(folder.FullName, folder.SpecialUse, state.UidValidity, null, null, state.MessageCount, state.UnseenCount, null);
        await lease.IndexStore.UpsertMailFolderAsync(
            lease.Mailbox.Id,
            state.MessageCount is 0 ? storedState with { UidNext = state.UidNext, HighestModSeq = state.HighestModSeq, InitialSyncCompletedUtc = DateTimeOffset.UtcNow } : storedState,
            CancellationToken.None);

        return true;
    }
}