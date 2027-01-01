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

    private MailChangeWorkplace(MailboxChangeLease lease, ChangeableMailFolders folders)
    {
        this.Lease = lease;
        this.Folders = folders;
        this.ReceivedSince = lease.Mailbox.MaxAge.GetReceivedSince(DateTimeOffset.UtcNow);
    }

    public MailboxChangeLease Lease { get; }

    public ChangeableMailFolders Folders { get; }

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
        return new(lease, ChangeableMailFolders.FromServer(serverFolders, storedFolders, lease.Mailbox.RootFolder, lease.Account.DeletionFolders));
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