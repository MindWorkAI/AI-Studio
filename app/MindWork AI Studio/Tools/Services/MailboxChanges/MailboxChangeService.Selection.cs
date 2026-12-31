using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.IndexStore;

namespace AIStudio.Tools.Services.MailboxChanges;

/// <remarks>
/// What follows finds out which mails a change is about, by the index alone. Nothing changes here. Whoever
/// asks makes sure that the provider of the chat may read the mailbox, cf. MailboxRetrievalService.GetReadableMailboxes.
/// </remarks>
public sealed partial class MailboxChangeService
{
    /// <summary>
    /// Reads which folders a mailbox has, and how far its index reaches.
    /// </summary>
    /// <param name="mailbox">The mailbox.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The coverage, or null when the index cannot be read right now.</returns>
    public async Task<MailboxCoverage?> GetCoverageAsync(DataSourceMailbox mailbox, CancellationToken token)
    {
        var indexStore = await this.getIndexStore(token);
        return indexStore.IsAvailable
            ? (await MailboxRetrievalService.ReadCoverageAsync(indexStore, mailbox, DateTimeOffset.UtcNow, token)).WithLastSync(this.mailboxAccess.GetLastSyncUtc(mailbox.Id))
            : null;
    }

    /// <summary>
    /// Finds every mail of a mailbox which meets the conditions, however many there are.
    /// </summary>
    /// <param name="mailbox">The mailbox.</param>
    /// <param name="filter">The conditions.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The ids of the mails, the most recently received first, or null when the index cannot be read right now.</returns>
    public async Task<IReadOnlyList<string>?> FindMailIdsAsync(DataSourceMailbox mailbox, MailFilter filter, CancellationToken token)
    {
        var indexStore = await this.getIndexStore(token);
        return indexStore.IsAvailable ? await indexStore.QueryMailsAsync(mailbox.Id, filter, 0, int.MaxValue, token) : null;
    }

    /// <summary>
    /// Reads the subjects and the like of mails.
    /// </summary>
    /// <param name="mailbox">The mailbox.</param>
    /// <param name="mailIds">The mails.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The mails in the given order, without those which do not lie in this mailbox, or null when the index cannot be read right now.</returns>
    public async Task<IReadOnlyList<MailSummary>?> GetSummariesAsync(DataSourceMailbox mailbox, IReadOnlyList<string> mailIds, CancellationToken token)
    {
        var indexStore = await this.getIndexStore(token);
        return indexStore.IsAvailable ? await indexStore.GetMailSummariesAsync(mailbox.Id, mailIds, token) : null;
    }
}