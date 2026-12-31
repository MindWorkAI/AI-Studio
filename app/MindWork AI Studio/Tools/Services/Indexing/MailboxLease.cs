using AIStudio.Tools.Mail;

namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// The connection of a mailbox while somebody outside a sync works with it, cf. DataSourceEmbeddingService.UseMailboxConnectionAsync.
/// </summary>
/// <remarks>
/// Hand the CommandToken to every command, and nothing else: a command which is cancelled leaves the
/// connection in an unknown state, so it is closed, and the next sync has to sign in anew. Therefore,
/// a caller who lost interest, e.g., since the user closed a dialog, ends the work only between two
/// commands, cf. ThrowIfStopped.
/// </remarks>
public sealed class MailboxLease
{
    private readonly CancellationToken stopToken;

    internal MailboxLease(ImapMailboxConnector connector, CancellationToken commandToken, CancellationToken stopToken)
    {
        this.Connector = connector;
        this.CommandToken = commandToken;
        this.stopToken = stopToken;
    }

    /// <summary>
    /// The connection, signed in. It goes back once the work is done, so never dispose of it nor keep it.
    /// </summary>
    public ImapMailboxConnector Connector { get; }

    /// <summary>
    /// Ends a command when the lease took too long, or the mailbox was deleted.
    /// </summary>
    public CancellationToken CommandToken { get; }

    /// <summary>
    /// Whether the caller lost interest.
    /// </summary>
    internal bool IsStopped => this.stopToken.IsCancellationRequested;

    /// <summary>
    /// Ends the work when the caller lost interest. Call it between two commands, where it does no harm to the connection.
    /// </summary>
    /// <exception cref="OperationCanceledException">The caller lost interest.</exception>
    public void ThrowIfStopped() => this.stopToken.ThrowIfCancellationRequested();
}