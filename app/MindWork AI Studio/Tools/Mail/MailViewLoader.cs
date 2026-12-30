using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Services.Indexing;

using MailKit;

namespace AIStudio.Tools.Mail;

/// <summary>
/// Loads one mail for the viewer: from the index, which has it at once, and from its server, which has it as it is.
/// </summary>
/// <param name="mailboxes">Reaches the server of the mailbox.</param>
/// <param name="indexStore">The index, which knows where the mail lies.</param>
/// <param name="mailboxId">The id of the mailbox.</param>
/// <param name="mailId">The id of the mail.</param>
public sealed class MailViewLoader(IMailboxAccess mailboxes, IndexStoreClient indexStore, string mailboxId, string mailId)
{
    /// <summary>
    /// How long the images of a mail may begin to arrive. The rest of the minute a lease lasts is for the last one.
    /// </summary>
    internal TimeSpan ImageTimeLimit { get; init; } = TimeSpan.FromSeconds(40);

    /// <summary>
    /// Reads the mail as the last sync left it.
    /// </summary>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The mail, or null when the index does not know it anymore.</returns>
    public async Task<MailView?> LoadFromIndexAsync(CancellationToken token) => await indexStore.GetMailAsync(mailboxId, mailId, token) is { } mail ? MailViewReader.FromIndex(mail) : null;

    /// <summary>
    /// Reads the mail from its server.
    /// </summary>
    /// <remarks>
    /// Waits as long as it takes until the connection is free, since the user sees the mail from the
    /// index meanwhile and can close the viewer at any time.
    /// </remarks>
    /// <param name="onSearching">Called once the mail is at none of the places the index knows, before a sync looks for it. That sync may take a while.</param>
    /// <param name="token">Tells that the user closed the viewer.</param>
    /// <returns>The mail, or why it could not be read.</returns>
    /// <exception cref="OperationCanceledException">The user closed the viewer.</exception>
    public Task<MailServerResult<MailView>> LoadFromServerAsync(Func<Task> onSearching, CancellationToken token)
    {
        return this.UseMailAsync(ReadViewAsync, onSearching, token);

        static async Task<MailView> ReadViewAsync(MailboxLease lease, IMessageSummary summary) => MailViewReader.FromServer(await ServerMailReader.ReadAsync(lease, summary));
    }

    /// <summary>
    /// Loads the images which came with the mail, from its HTML and from its server.
    /// </summary>
    /// <remarks>
    /// All of them arrive over one lease. Not every image may be there afterward, cf. MailImages.GetMissing:
    /// the time of the lease is limited, and the connection may break. Whatever arrived until then stays.
    /// </remarks>
    /// <param name="images">The images of the mail. The loaded ones go into it.</param>
    /// <param name="onSearching">Called once the mail is at none of the places the index knows, before a sync looks for it. That sync may take a while.</param>
    /// <param name="token">Tells that the user closed the viewer.</param>
    /// <returns>The images, or why the server could not be asked for them.</returns>
    /// <exception cref="OperationCanceledException">The user closed the viewer.</exception>
    public async Task<MailServerResult<MailImages>> LoadEmbeddedImagesAsync(MailImages images, Func<Task> onSearching, CancellationToken token)
    {
        MailEmbeddedImages.ReadFromHtml(images);
        return images.GetMissing(MailImageKind.EMBEDDED).Count is 0
            ? new(MailSearchOutcome.FOUND, Value: images)
            : await this.UseMailAsync(FetchAsync, onSearching, token);

        async Task<MailImages> FetchAsync(MailboxLease lease, IMessageSummary summary)
        {
            await MailEmbeddedImages.FetchAsync(lease, summary, images, this.ImageTimeLimit);
            return images;
        }
    }

    /// <summary>
    /// Finds the mail on its server and works with it, once more after a sync when it is not where the index says.
    /// </summary>
    /// <remarks>
    /// Somebody may have moved the mail since the last sync, e.g., from the inbox into an archive. Only
    /// a sync can tell where to, since a mail has another number in every folder. The search is done
    /// again only once: whatever a sync does not find is deleted, or in a folder AI Studio leaves out.
    /// </remarks>
    private async Task<MailServerResult<T>> UseMailAsync<T>(Func<MailboxLease, IMessageSummary, Task<T>> useAsync, Func<Task> onSearching, CancellationToken token) where T : class
    {
        var firstResult = await this.TryUseMailAsync(useAsync, token);
        if (firstResult.Outcome is not MailSearchOutcome.NOT_FOUND)
            return firstResult;

        await onSearching();
        return await mailboxes.SyncMailboxAsync(mailboxId, token)
            ? await this.TryUseMailAsync(useAsync, token)
            : firstResult with { Outcome = MailSearchOutcome.NOT_FOUND_WITHOUT_SYNC };
    }

    private async Task<MailServerResult<T>> TryUseMailAsync<T>(Func<MailboxLease, IMessageSummary, Task<T>> useAsync, CancellationToken token) where T : class
    {
        if (await indexStore.GetMailAsync(mailboxId, mailId, token) is not { Locations.Count: > 0 } mail)
            return new(MailSearchOutcome.NOT_FOUND);

        var folders = await indexStore.GetMailFoldersAsync(mailboxId, token);
        var result = await mailboxes.UseMailboxConnectionAsync(mailboxId, Timeout.InfiniteTimeSpan, FindAndUseAsync, token);
        return result switch
        {
            { Status: MailboxLeaseStatus.DONE, Value: { } value } => new(MailSearchOutcome.FOUND, Value: value),
            { Status: MailboxLeaseStatus.DONE } => new(MailSearchOutcome.NOT_FOUND),

            _ => new(MailSearchOutcome.NOT_SEARCHED, result.Status, result.Failure),
        };

        async Task<T?> FindAndUseAsync(MailboxLease lease) => await ServerMailReader.FindAsync(lease, mailboxId, mailId, mail.Locations, folders) is { } summary ? await useAsync(lease, summary) : null;
    }
}