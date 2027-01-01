using AIStudio.Tools.Mail;

namespace AIStudio.Tools.Databases.IndexStore;

/// <remarks>
/// When AI Studio itself changes mails on the server, the index follows right away through these,
/// instead of waiting for the next sync to find it out. Nothing is embedded again for that: only
/// where the mails lie changes.
/// </remarks>
public abstract partial class IndexStoreClient
{
    /// <summary>
    /// Reads where mails lie on the server.
    /// </summary>
    /// <param name="dataSourceId">The mailbox.</param>
    /// <param name="mailIds">The ids of the mails.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The mails in the order of the given ids, without those which the mailbox does not hold or which lie nowhere at the moment.</returns>
    public abstract Task<IReadOnlyList<MailPlaces>> GetMailPlacesAsync(string dataSourceId, IReadOnlyCollection<string> mailIds, CancellationToken token);

    /// <summary>
    /// Finds out which mails the index still holds, so that they can be linked to a place again without embedding them.
    /// </summary>
    /// <remarks>
    /// Mails which lie nowhere at the moment count as well, as long as no sync has deleted them, cf. GetOrphanedMailsAsync.
    /// </remarks>
    /// <param name="dataSourceId">The mailbox.</param>
    /// <param name="mailIds">The ids of the mails.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The ids of those mails which the index holds.</returns>
    public abstract Task<IReadOnlySet<string>> GetKnownMailIdsAsync(string dataSourceId, IReadOnlyCollection<string> mailIds, CancellationToken token);

    /// <summary>
    /// Follows mails which were moved from one folder into another one.
    /// </summary>
    /// <remarks>
    /// All of it happens in a single transaction, so no mail lies nowhere in between, and nobody takes
    /// it for one which is gone. The flags move along, as they do on the server. Should the index still
    /// hold one of the new UIDs for another mail, that location moves over as with UpsertMailAsync. UIDs
    /// which the index does not hold in the old folder are ignored.
    /// </remarks>
    /// <param name="dataSourceId">The mailbox.</param>
    /// <param name="sourceFolderPath">The path of the folder the mails lay in.</param>
    /// <param name="targetFolderPath">The path of the folder they lie in now. It has to be another one, and stored.</param>
    /// <param name="newUids">The UID of each mail in its new folder, by the UID it had in the old one.</param>
    /// <param name="token">The cancellation token.</param>
    public abstract Task MoveMailLocationsAsync(string dataSourceId, string sourceFolderPath, string targetFolderPath, IReadOnlyDictionary<long, long> newUids, CancellationToken token);

    /// <summary>
    /// Follows a folder which got another name, together with the folders inside it.
    /// </summary>
    /// <remarks>
    /// Where the mails lie and how far the sync got stays as it is, so the next sync has nothing to do.
    /// When the index still holds a folder under one of the new paths, that one is gone on the server, and
    /// gives way as with DeleteMailFolderAsync. All of it happens in a single transaction. Calling this a
    /// second time changes nothing.
    /// </remarks>
    /// <param name="dataSourceIds">The mailboxes of the account, which all share its folders. One which does not hold the folder stays as it is.</param>
    /// <param name="rename">The folder and its new name.</param>
    /// <param name="token">The cancellation token.</param>
    public abstract Task RenameMailFolderAsync(IReadOnlyCollection<string> dataSourceIds, MailFolderRename rename, CancellationToken token);
}