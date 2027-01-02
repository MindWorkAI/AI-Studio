using System.Collections.Concurrent;

using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.IndexStore;

namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// Works out from the index whom the user of a mailbox knows.
/// </summary>
/// <remarks>
/// Reading all addresses of a large mailbox takes a few tenths of a second. Several lists of sources may ask at once, so the
/// result stays in memory for a minute, and whoever asks meanwhile shares it. After that, it goes: with many contacts, it
/// takes some megabytes.
/// </remarks>
/// <param name="clock">The clock.</param>
public sealed class MailboxKnowledgeReader(TimeProvider clock)
{
    private static readonly TimeSpan KEEPING_TIME = TimeSpan.FromMinutes(1);

    private readonly SharedRequests<string, MailboxKnowledge> runningReads = new();
    private readonly ConcurrentDictionary<string, KeptKnowledge> keptKnowledge = new(StringComparer.Ordinal);

    /// <summary>
    /// Reads whom the user of a mailbox knows, or takes what was read within the last minute.
    /// </summary>
    /// <param name="indexStore">The index store, which has to be available.</param>
    /// <param name="mailbox">The mailbox.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>Whom the user knows.</returns>
    public async Task<MailboxKnowledge> ReadAsync(IndexStoreClient indexStore, DataSourceMailbox mailbox, CancellationToken token) =>
        this.keptKnowledge.TryGetValue(mailbox.Id, out var kept) && clock.GetElapsedTime(kept.ReadAt) < KEEPING_TIME
            ? kept.Knowledge
            : await this.runningReads.RunAsync(mailbox.Id, sharedToken => this.ReadAndKeepAsync(indexStore, mailbox, sharedToken), token);

    private async Task<MailboxKnowledge> ReadAndKeepAsync(IndexStoreClient indexStore, DataSourceMailbox mailbox, CancellationToken token)
    {
        var uses = await indexStore.GetMailAddressUsesAsync(mailbox.Id, token);
        var folders = await indexStore.GetMailFoldersAsync(mailbox.Id, token);
        var headerBlocks = await indexStore.GetReceivedHeaderBlocksAsync(mailbox.Id, MailboxKnowledge.FindOwnDomains(uses, mailbox.Username), MailAuthenticationPattern.MAX_MAILS_TO_LEARN_FROM, token);
        var pattern = MailAuthenticationPattern.Learn(headerBlocks.Select(headerBlock => MailAuthenticationReader.ReadIdentifier(MailViewReader.ReadHeaders(headerBlock))).ToList());

        // Until the first sync of the sent mails is done, somebody the user wrote to may look like a stranger:
        var knowsSentMails = folders.Any(folder => folder is { SpecialUse: MailFolderSpecialUse.SENT, InitialSyncCompletedUtc: not null });
        var knowledge = new MailboxKnowledge(uses, knowsSentMails, mailbox.Username, pattern, await ConfusableCharacters.LoadAsync(token));

        var kept = new KeptKnowledge(knowledge, clock.GetTimestamp());
        this.keptKnowledge[mailbox.Id] = kept;
        _ = this.ForgetLaterAsync(mailbox.Id, kept);
        return knowledge;
    }

    private async Task ForgetLaterAsync(string mailboxId, KeptKnowledge kept)
    {
        await Task.Delay(KEEPING_TIME, clock);

        // Only this one, since somebody may have read it again meanwhile:
        this.keptKnowledge.TryRemove(KeyValuePair.Create(mailboxId, kept));
    }

    /// <param name="Knowledge">Whom the user knows.</param>
    /// <param name="ReadAt">When it was read, as a timestamp of the clock.</param>
    private sealed record KeptKnowledge(MailboxKnowledge Knowledge, long ReadAt);
}