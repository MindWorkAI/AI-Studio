using AIStudio.Tools.Databases;
using AIStudio.Tools.Databases.IndexStore;

namespace AIStudio.Tools.Mail;

/// <summary>
/// Reads from the index how the mails among the sources of an answer are marked.
/// </summary>
/// <remarks>
/// A source keeps only its title and its address. The marking is read when a list shows it, so that the mails of older chats have theirs, too.
/// </remarks>
/// <param name="databaseClientProvider">Opens the index.</param>
public sealed class MailMarkingReader(DatabaseClientProvider databaseClientProvider)
{
    /// <summary>
    /// Opens the index. The tests bring one of their own.
    /// </summary>
    internal Func<CancellationToken, Task<IndexStoreClient>> OpenIndexAsync { get; init; } = databaseClientProvider.GetIndexStoreAsync;

    /// <summary>
    /// Reads the markings of mails, with one question for each mailbox.
    /// </summary>
    /// <remarks>
    /// On a thread of its own, since SQLite works synchronously behind its async methods, and since the index may still be opening.
    /// </remarks>
    /// <param name="mails">The mails.</param>
    /// <param name="token">Ends the reading when nobody needs the markings anymore.</param>
    /// <returns>The markings of the mails which have any. A mail the index does not know, or cannot say anything about right now, is left out.</returns>
    public Task<IReadOnlyDictionary<SourceMailLocation, MailMarking>> ReadAsync(IReadOnlyList<SourceMailLocation> mails, CancellationToken token) => Task.Run(() => this.ReadCoreAsync(mails, token), token);

    private async Task<IReadOnlyDictionary<SourceMailLocation, MailMarking>> ReadCoreAsync(IReadOnlyList<SourceMailLocation> mails, CancellationToken token)
    {
        var markings = new Dictionary<SourceMailLocation, MailMarking>();
        var indexStore = await this.OpenIndexAsync(token);
        foreach (var mailbox in mails.GroupBy(mail => mail.MailboxId, StringComparer.Ordinal))
        {
            var summaries = await indexStore.GetMailSummariesAsync(mailbox.Key, mailbox.Select(mail => mail.MailId).ToList(), token);
            foreach (var summary in summaries.Where(summary => summary.Importance is not MailImportance.NORMAL || summary.EncryptionKind is not MailEncryptionKind.NONE))
                markings[new(mailbox.Key, summary.MailId)] = new(summary.Importance, summary.EncryptionKind);
        }

        return markings;
    }
}