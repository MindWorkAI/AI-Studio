using AIStudio.Tools.Mail;

namespace AIStudio.Tools.Databases.ProvenanceStore;

public sealed partial class NoProvenanceStoreClient
{
    public override Task<bool> BeginMailboxChangeAsync(MailboxChange change, CancellationToken token) => Task.FromResult(false);

    /// <inheritdoc />
    /// <remarks>
    /// Unlike the other methods, this one does not pretend success: whoever changes a mail relies on
    /// it being noted before.
    /// </remarks>
    public override Task BeginMailChangeBatchAsync(Guid changeId, MailChangeBatch batch, CancellationToken token) =>
        Task.FromException(new InvalidOperationException(unavailableReason ?? "The provenance store is not available."));

    public override Task SettleMailChangeBatchAsync(Guid batchId, IReadOnlyDictionary<long, MailChangeOutcome> outcomes, CancellationToken token) => Task.CompletedTask;

    public override Task<IReadOnlyList<MailboxChangeOverview>> GetMailboxChangesAsync(Guid ownerId, CancellationToken token) => Task.FromResult<IReadOnlyList<MailboxChangeOverview>>([]);

    public override Task<IReadOnlyList<MailChangeBatch>> GetMailChangeBatchesAsync(Guid changeId, MailChangeState state, CancellationToken token) => Task.FromResult<IReadOnlyList<MailChangeBatch>>([]);

    /// <inheritdoc />
    /// <remarks>
    /// This one does not pretend success either: whoever renames a folder relies on the earlier changes
    /// staying undoable.
    /// </remarks>
    public override Task RenameMailFolderAsync(IReadOnlyCollection<string> mailboxIds, MailFolderRename rename, CancellationToken token) =>
        Task.FromException(new InvalidOperationException(unavailableReason ?? "The provenance store is not available."));

    public override Task<int> DeleteMailboxChangesAsync(IReadOnlyCollection<Guid> ownerIds, CancellationToken token, DateTimeOffset? createdBefore = null) => Task.FromResult(0);

    public override Task<IReadOnlyList<Guid>> GetMailboxChangeOwnerIdsAsync(CancellationToken token) => Task.FromResult<IReadOnlyList<Guid>>([]);
}