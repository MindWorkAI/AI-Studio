using System.Diagnostics;

using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;

namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// The connection of a mailbox while somebody changes mails with it, together with the index, which has to follow.
/// </summary>
/// <remarks>
/// Meanwhile, no sync reads the index of the mailbox, and no backup copies it. So work in small steps,
/// each of which changes mails on the server and then the index, and ask ShouldEnd before each one.
/// Whoever gets the connection next finds an index which fits to the server.
/// </remarks>
public sealed class MailboxChangeLease
{
    private readonly MailboxLease lease;
    private readonly IndexingPauses pauses;
    private readonly TimeSpan share;
    private readonly long startedAt = Stopwatch.GetTimestamp();

    internal MailboxChangeLease(MailboxLease lease, DataSourceMailbox mailbox, MailAccount account, IndexStoreClient indexStore, IndexingPauses pauses, TimeSpan share)
    {
        this.lease = lease;
        this.Mailbox = mailbox;
        this.Account = account;
        this.IndexStore = indexStore;
        this.pauses = pauses;
        this.share = share;
    }

    /// <summary>
    /// The settings of the mailbox as they are now. They may have changed since the user asked for the change.
    /// </summary>
    public DataSourceMailbox Mailbox { get; }

    /// <summary>
    /// What the settings say right now about the account of the mailbox, which other mailboxes may share.
    /// </summary>
    public MailAccount Account { get; }

    /// <summary>
    /// The index of the mailbox. Finish what a command changed there without any token: once the server did its part, the index has to follow.
    /// </summary>
    public IndexStoreClient IndexStore { get; }

    /// <inheritdoc cref="MailboxLease.Connector"/>
    public ImapMailboxConnector Connector => this.lease.Connector;

    /// <inheritdoc cref="MailboxLease.CommandToken"/>
    public CancellationToken CommandToken => this.lease.CommandToken;

    /// <summary>
    /// Whether to end the work before the next step and, when something is left, to carry on with another lease.
    /// </summary>
    /// <remarks>
    /// It is so once the share of the time is used up, since a sync may wait, and every other data source
    /// for it; once a backup waits; and once the user stopped the change or deleted the mailbox.
    /// </remarks>
    public bool ShouldEnd => this.lease.IsStopped || this.CommandToken.IsCancellationRequested || this.pauses.IsPaused || Stopwatch.GetElapsedTime(this.startedAt) >= this.share;
}