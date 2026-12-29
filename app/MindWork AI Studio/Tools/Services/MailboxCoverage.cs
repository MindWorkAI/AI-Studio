using AIStudio.Tools.Databases.IndexStore;

namespace AIStudio.Tools.Services;

/// <summary>
/// How far the index of a mailbox reaches, so that an answer from it can say what it does not cover.
/// </summary>
/// <param name="ReceivedSinceUtc">Since when mails are indexed, or null when all of them are. Flagged mails and drafts are indexed regardless of their age.</param>
/// <param name="LastCompleteSyncUtc">When the index last held everything the server had, or null while the first sync is still running. The end of the last complete sync, unless WithLastSync knows a later time.</param>
/// <param name="SignInRefusedAtUtc">When the server refused to let AI Studio sign in, or null when it did not. Until the user deals with that, no new mail arrives in the index.</param>
/// <param name="UpdatesPausedSinceUtc">Since when the user paused the updates of the mailbox, or null while they run. Until the user resumes them, no new mail arrives in the index.</param>
/// <param name="PendingRemovalCount">How many mails the index still holds although a sync would have removed them, waiting for the user to agree, or null when there are none.</param>
/// <param name="Folders">The folders of the mailbox and how far their sync got, ordered by path.</param>
public sealed record MailboxCoverage(DateTimeOffset? ReceivedSinceUtc, DateTimeOffset? LastCompleteSyncUtc, DateTimeOffset? SignInRefusedAtUtc, DateTimeOffset? UpdatesPausedSinceUtc, int? PendingRemovalCount, IReadOnlyList<MailFolderRecord> Folders)
{
    /// <summary>
    /// Takes over when the index was last found to hold everything, should that be later than the last sync the index store knows of.
    /// </summary>
    /// <remarks>
    /// While nothing changes in a mailbox, AI Studio only compares its folders and syncs it about
    /// once an hour. Without this, a model would tell the user that the mails of the last hour are
    /// missing, although there were none.
    /// </remarks>
    /// <param name="lastSyncUtc">The time from DataSourceEmbeddingService.GetLastSyncUtc.</param>
    /// <returns>The coverage with the later one of both times. The same coverage while the first sync is still running.</returns>
    public MailboxCoverage WithLastSync(DateTimeOffset? lastSyncUtc) => this.LastCompleteSyncUtc < lastSyncUtc ? this with { LastCompleteSyncUtc = lastSyncUtc } : this;
}