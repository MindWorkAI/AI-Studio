using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// Everything a change needs while it holds the connection of its mailbox.
/// </summary>
/// <remarks>
/// It also knows which folder is open. Only one can be at a time, and every UID in a command refers to it.
/// </remarks>
internal sealed class MailChangeWorkplace
{
    private string? openFolderPath;
    private MailFolderForChanges? openFolder;

    private MailChangeWorkplace(MailboxChangeLease lease, IReadOnlyList<MailServerFolder> serverFolders, IReadOnlyList<MailFolderRecord> storedFolders)
    {
        this.Lease = lease;
        this.ServerFolders = serverFolders;
        this.Folders = ChangeableMailFolders.FromServer(serverFolders, storedFolders, lease.Mailbox.RootFolder, lease.Account.DeletionFolders);
        this.ReceivedSince = lease.Mailbox.MaxAge.GetReceivedSince(DateTimeOffset.UtcNow);
    }

    public MailboxChangeLease Lease { get; }

    /// <summary>
    /// The folders as the server lists them.
    /// </summary>
    public IReadOnlyList<MailServerFolder> ServerFolders { get; private set; }

    /// <summary>
    /// The folders in which the AI may change mails. The one for deleted mails is never among them.
    /// </summary>
    public ChangeableMailFolders Folders { get; }

    /// <summary>
    /// The folder for deleted mails, or null as long as this change has nothing to do with it, cf. UseDeletionFolderAsync.
    /// </summary>
    public MailFolderRecord? DeletionFolder { get; private set; }

    /// <summary>
    /// The first day of the period of the mailbox, or null for all mails.
    /// </summary>
    public DateTimeOffset? ReceivedSince { get; }

    public ImapMailboxConnector Connector => this.Lease.Connector;

    public IndexStoreClient Index => this.Lease.IndexStore;

    public string MailboxId => this.Lease.Mailbox.Id;

    /// <summary>
    /// Whether at least one batch was sent. Every lease sends one, or a change which has to share the connection would never end.
    /// </summary>
    public bool HasSentBatch { get; set; }

    /// <summary>
    /// Whether to give the connection back before the next batch.
    /// </summary>
    public bool MustEnd => this.HasSentBatch && this.Lease.ShouldEnd;

    /// <summary>
    /// The folders in which mails changed. The index has to learn how many lie there now.
    /// </summary>
    public HashSet<string> ChangedFolderPaths { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Finds out which folders there are right now.
    /// </summary>
    /// <param name="lease">The connection.</param>
    public static async Task<MailChangeWorkplace> EnterAsync(MailboxChangeLease lease)
    {
        var storedFolders = await lease.IndexStore.GetMailFoldersAsync(lease.Mailbox.Id, CancellationToken.None);
        var serverFolders = await lease.Connector.GetFoldersAsync(false, lease.CommandToken);
        return new(lease, serverFolders, storedFolders);
    }

    /// <summary>
    /// Finds a folder mails go into, or come from, with this change: one in which the AI may change mails, or the one for deleted mails.
    /// </summary>
    /// <param name="folderPath">The full path of the folder.</param>
    /// <returns>The folder, or null when this change has nothing to do there.</returns>
    public MailFolderRecord? FindFolder(string folderPath) => this.Folders.Find(folderPath) ?? (this.DeletionFolder?.Path == folderPath ? this.DeletionFolder : null);

    /// <summary>
    /// Lets mails go into the folder for deleted mails, and come back from there. Only a deletion, and undoing one, asks for it.
    /// </summary>
    /// <remarks>
    /// No index knows the folder, so the server tells how it is numbered right now.
    /// </remarks>
    /// <param name="folderPath">The full path of the folder.</param>
    /// <returns>False when there is no such folder on the server.</returns>
    public async Task<bool> UseDeletionFolderAsync(string folderPath)
    {
        if (this.ServerFolders.FirstOrDefault(folder => folder.CanSelect && folder.FullName == folderPath) is not { } serverFolder || await this.GetStateAsync(folderPath) is not { } state)
            return false;

        this.DeletionFolder = new(folderPath, serverFolder.SpecialUse, state.UidValidity, null, null, null, null, null);
        return true;
    }

    /// <summary>
    /// Creates the folder which AI Studio uses for deleted mails unless the user chose another one. Should it exist already, nothing happens.
    /// </summary>
    public async Task CreateDeletionFolderAsync()
    {
        await this.Connector.CreateFolderAsync(string.Empty, MailDeletionFolder.DEFAULT_NAME, this.Lease.CommandToken);

        // Listing the folders closes the open one:
        this.openFolder = null;
        this.ServerFolders = await this.Connector.GetFoldersAsync(false, this.Lease.CommandToken);
    }

    /// <summary>
    /// Takes mails which no longer lie in a folder out of the index, and out of the index of every other mailbox of the same account.
    /// </summary>
    /// <param name="folderPath">The full path of the folder.</param>
    /// <param name="uidValidity">The UIDVALIDITY the UIDs belong to. An index which knows another one is left alone, since there, they stand for other mails.</param>
    /// <param name="uids">The UIDs the mails had in the folder.</param>
    public async Task ForgetPlacesAsync(string folderPath, long uidValidity, IReadOnlyCollection<long> uids)
    {
        if (uids.Count is 0)
            return;

        foreach (var mailboxId in this.Lease.Account.OtherMailboxIds.Prepend(this.MailboxId))
            if ((await this.Index.GetMailFoldersAsync(mailboxId, CancellationToken.None)).Any(folder => folder.Path == folderPath && folder.UidValidity == uidValidity))
                await this.Index.RemoveMailLocationsAsync(mailboxId, folderPath, uids, CancellationToken.None);
    }

    /// <summary>
    /// Looks which mails still lie in a folder where the index knows them, and takes the others out of the index.
    /// </summary>
    /// <param name="folderPath">The full path of the folder. AI Studio may read it, but need not be allowed to change anything there.</param>
    /// <param name="uids">The UIDs of the mails according to the index.</param>
    /// <returns>The UIDs of the mails which are still there, or null when the server cannot tell, e.g., since it numbered the folder anew.</returns>
    public async Task<IReadOnlySet<long>?> FindRemainingMailsAsync(string folderPath, IReadOnlyCollection<long> uids)
    {
        var storedFolder = (await this.Index.GetMailFoldersAsync(this.MailboxId, CancellationToken.None)).FirstOrDefault(folder => folder.Path == folderPath);
        if (storedFolder is null || !this.ServerFolders.Any(folder => folder.CanSelect && folder.FullName == folderPath) || (await this.OpenForReadingAsync(folderPath)).UidValidity != storedFolder.UidValidity)
            return null;

        var remainingUids = (await this.Connector.FetchFlagsAsync(uids, null, this.Lease.CommandToken)).Keys.ToHashSet();
        await this.ForgetPlacesAsync(folderPath, storedFolder.UidValidity, uids.Except(remainingUids).ToList());
        return remainingUids;
    }

    /// <summary>
    /// Opens a folder to change its mails, unless it is open already.
    /// </summary>
    /// <param name="folderPath">The full path of the folder.</param>
    public async Task<MailFolderForChanges> OpenForChangesAsync(string folderPath)
    {
        if (this.openFolder is { } folder && this.openFolderPath == folderPath)
            return folder;

        this.openFolder = null;
        folder = await this.Connector.OpenFolderForChangesAsync(folderPath, this.Lease.CommandToken);
        this.openFolderPath = folderPath;
        this.openFolder = folder;
        return folder;
    }

    /// <summary>
    /// Opens a folder to look at its mails.
    /// </summary>
    /// <param name="folderPath">The full path of the folder.</param>
    public Task<MailFolderState> OpenForReadingAsync(string folderPath)
    {
        this.openFolder = null;
        return this.Connector.OpenFolderAsync(folderPath, this.Lease.CommandToken);
    }

    /// <summary>
    /// Asks how a folder stands.
    /// </summary>
    /// <param name="folderPath">The full path of the folder.</param>
    public Task<MailFolderState?> GetStateAsync(string folderPath)
    {
        // Should it be the open one, the connector closes it:
        if (this.openFolderPath == folderPath)
            this.openFolder = null;

        return this.Connector.GetFolderStateAsync(folderPath, this.Lease.CommandToken);
    }
}