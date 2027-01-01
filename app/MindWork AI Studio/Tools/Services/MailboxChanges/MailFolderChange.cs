using AIStudio.Tools.Mail;
using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// Creates or renames a single folder.
/// </summary>
/// <remarks>
/// The list of the folders decides, before the command and after it: beforehand, whether it may be sent at all, and
/// afterward, what the server did. Its answer alone does not tell, and none comes when the connection breaks. So the
/// command is sent once at most. When the answer is missing, another lease looks what became of it.
/// </remarks>
internal abstract class MailFolderChange
{
    /// <summary>
    /// What came of it, or null as long as nobody knows.
    /// </summary>
    public MailFolderOutcome? Outcome { get; protected set; }

    /// <summary>
    /// The mailboxes whose indexes have to look at the folders anew.
    /// </summary>
    public IReadOnlyList<string> MailboxIdsToSync { get; protected set; } = [];

    /// <summary>
    /// Whether the command was sent. From then on, it is never sent again.
    /// </summary>
    public bool WasSent { get; private set; }

    /// <summary>
    /// Whether the change had the connection since this was reset. Otherwise, a failure means that no connection came about.
    /// </summary>
    public bool HadConnection { get; set; }

    /// <summary>
    /// Sends the command, unless an earlier lease did so, and finds out what the server made of it.
    /// </summary>
    /// <param name="lease">The connection.</param>
    /// <param name="stopToken">Tells that the user stopped the change. It counts only as long as nothing was sent.</param>
    public async Task<bool> WorkAsync(MailboxChangeLease lease, CancellationToken stopToken)
    {
        this.HadConnection = true;
        var statusWithoutChange = this.WasSent ? MailboxChangeStatus.CONNECTION_FAILED : MailboxChangeStatus.FOLDER_REFUSED;
        var serverFolders = await lease.Connector.GetFoldersAsync(false, lease.CommandToken);
        if (!this.WasSent)
        {
            var obstacle = stopToken.IsCancellationRequested ? MailboxChangeStatus.STOPPED : this.FindObstacle(lease, serverFolders);
            if (obstacle is { } status)
            {
                this.Outcome = new(status);
                return true;
            }

            this.WasSent = true;
            try
            {
                await this.SendAsync(lease);
            }
            catch (MailboxConnectionException exception) when (exception.Failure is MailboxConnectionFailure.SERVER_ERROR)
            {
                // The server said no, or something nobody expected. What it did shows the list of the folders.
            }

            serverFolders = await lease.Connector.GetFoldersAsync(false, lease.CommandToken);
        }

        await this.SettleAsync(lease, serverFolders, statusWithoutChange);
        return true;
    }

    /// <summary>
    /// Finds out what speaks against the change, by the folders the server has right now.
    /// </summary>
    /// <param name="lease">The connection.</param>
    /// <param name="serverFolders">The folders.</param>
    /// <returns>The obstacle, or null when there is none.</returns>
    protected abstract MailboxChangeStatus? FindObstacle(MailboxChangeLease lease, IReadOnlyList<MailServerFolder> serverFolders);

    /// <summary>
    /// Sends the command.
    /// </summary>
    /// <param name="lease">The connection.</param>
    protected abstract Task SendAsync(MailboxChangeLease lease);

    /// <summary>
    /// Finds out what the server did, and lets the databases follow.
    /// </summary>
    /// <remarks>
    /// It sets the outcome as soon as the server is known to have done its part. Whatever fails afterward changes nothing about that.
    /// </remarks>
    /// <param name="lease">The connection.</param>
    /// <param name="serverFolders">The folders the server has now.</param>
    /// <param name="statusWithoutChange">How the change ended when the server did nothing.</param>
    protected abstract Task SettleAsync(MailboxChangeLease lease, IReadOnlyList<MailServerFolder> serverFolders, MailboxChangeStatus statusWithoutChange);
}