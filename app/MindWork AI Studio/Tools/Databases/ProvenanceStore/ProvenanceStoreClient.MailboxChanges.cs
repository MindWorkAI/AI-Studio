using AIStudio.Tools.Mail;

namespace AIStudio.Tools.Databases.ProvenanceStore;

/// <remarks>
/// The changes AI Studio made to mails on behalf of a chat, so that the user can undo them. They live
/// here since they go with their chat, and since they cannot be rebuilt: unlike the index, nothing on
/// the server tells what AI Studio changed.<br/><br/>
/// Each step is noted before it is sent to the server, and settled afterward. So whatever happens in
/// between, at most the mails of one step are in an unknown state.
/// </remarks>
public abstract partial class ProvenanceStoreClient
{
    /// <summary>
    /// Notes that a change is about to begin.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>False when this store cannot keep anything right now. Then change nothing, since nobody could undo it.</returns>
    public abstract Task<bool> BeginMailboxChangeAsync(MailboxChange change, CancellationToken token);

    /// <summary>
    /// Notes which mails the next step of a change is about to send to the server.
    /// </summary>
    /// <param name="changeId">The change.</param>
    /// <param name="batch">The step.</param>
    /// <param name="token">The cancellation token.</param>
    public abstract Task BeginMailChangeBatchAsync(Guid changeId, MailChangeBatch batch, CancellationToken token);

    /// <summary>
    /// Notes what the server made of a step.
    /// </summary>
    /// <remarks>
    /// When the step undoes another one, the mails which the server changed back are noted as undone there, in
    /// the same transaction. A mail which moved back also gets a new UID in the folder it was moved out of. An
    /// earlier change which had put it there learns the new one, so that it can be undone as well.
    /// </remarks>
    /// <param name="batchId">The step.</param>
    /// <param name="outcomes">What became of its mails, by the UID each of them has in the step. A mail which is missing stays as it is.</param>
    /// <param name="token">The cancellation token.</param>
    public abstract Task SettleMailChangeBatchAsync(Guid batchId, IReadOnlyDictionary<long, MailChangeOutcome> outcomes, CancellationToken token);

    /// <summary>
    /// Lists the changes which belong to a chat, the oldest first, together with those which undo another one.
    /// </summary>
    /// <param name="ownerId">The chat.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The changes.</returns>
    public abstract Task<IReadOnlyList<MailboxChangeOverview>> GetMailboxChangesAsync(Guid ownerId, CancellationToken token);

    /// <summary>
    /// Reads the mails of a change which are in some state.
    /// </summary>
    /// <param name="changeId">The change.</param>
    /// <param name="state">The state.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The steps in their order, each with those mails only. A step without any is missing.</returns>
    public abstract Task<IReadOnlyList<MailChangeBatch>> GetMailChangeBatchesAsync(Guid changeId, MailChangeState state, CancellationToken token);

    /// <summary>
    /// Lets the changes follow a folder which got another name, together with the folders inside it, so that they can still be undone.
    /// </summary>
    /// <remarks>
    /// It concerns the changes of every chat, whichever one the folder was renamed in. Calling this a second
    /// time changes nothing.
    /// </remarks>
    /// <param name="mailboxIds">The mailboxes of the account, which all share its folders.</param>
    /// <param name="rename">The folder and its new name.</param>
    /// <param name="token">The cancellation token.</param>
    public abstract Task RenameMailFolderAsync(IReadOnlyCollection<string> mailboxIds, MailFolderRename rename, CancellationToken token);

    /// <summary>
    /// Deletes the changes which belong to some chats.
    /// </summary>
    /// <param name="ownerIds">The chats.</param>
    /// <param name="token">The cancellation token.</param>
    /// <param name="createdBefore">Deletes only the changes which began before this moment, or all of them when null.</param>
    /// <returns>How many changes were deleted.</returns>
    public abstract Task<int> DeleteMailboxChangesAsync(IReadOnlyCollection<Guid> ownerIds, CancellationToken token, DateTimeOffset? createdBefore = null);

    /// <summary>
    /// Lists the chats which changes belong to.
    /// </summary>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The ids of the chats, each once.</returns>
    public abstract Task<IReadOnlyList<Guid>> GetMailboxChangeOwnerIdsAsync(CancellationToken token);
}