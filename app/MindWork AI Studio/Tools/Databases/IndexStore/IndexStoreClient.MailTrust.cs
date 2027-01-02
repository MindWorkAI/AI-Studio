using AIStudio.Tools.Mail.Trust;

namespace AIStudio.Tools.Databases.IndexStore;

/// <remarks>
/// What checking a mail for warning signs needs: whom the user knows, how the server signs its results about senders, and what
/// a model thought about a mail before. All of it concerns one mailbox, and nothing of one reaches another one.
/// </remarks>
public abstract partial class IndexStoreClient
{
    /// <summary>
    /// Counts how often each address appears in the mails of a mailbox, and whether the user wrote there or heard from there.
    /// </summary>
    /// <remarks>
    /// What the user sent lies in a folder which the server marks for sent mails. Drafts count neither as sent nor as received.
    /// An address with several names, or in several roles, comes in several entries.
    /// </remarks>
    /// <param name="dataSourceId">The mailbox.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The addresses with their counts, in no particular order.</returns>
    public abstract Task<IReadOnlyList<MailAddressUse>> GetMailAddressUsesAsync(string dataSourceId, CancellationToken token);

    /// <summary>
    /// Reads to whom the user sent answers to one mail.
    /// </summary>
    /// <param name="dataSourceId">The mailbox.</param>
    /// <param name="messageId">The Message-ID of the mail, without angle brackets.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The address of each recipient, once per answer.</returns>
    public abstract Task<IReadOnlyList<string>> GetAnswerRecipientsAsync(string dataSourceId, string messageId, CancellationToken token);

    /// <summary>
    /// Reads the header blocks of the newest mails which the user received from other domains.
    /// </summary>
    /// <param name="dataSourceId">The mailbox.</param>
    /// <param name="ownDomains">The domains of the user, whose mails often never pass the check of the server.</param>
    /// <param name="limit">How many header blocks to read at most.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The header blocks, those of the newest mails first.</returns>
    public abstract Task<IReadOnlyList<string>> GetReceivedHeaderBlocksAsync(string dataSourceId, IReadOnlyCollection<string> ownDomains, int limit, CancellationToken token);

    /// <summary>
    /// Reads what a model thought about mails before.
    /// </summary>
    /// <param name="dataSourceId">The mailbox.</param>
    /// <param name="mailIds">The ids of the mails.</param>
    /// <param name="ratingVersion">The version of the question which the model has to have answered.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The ratings by the id of their mail. A mail which changed since, or which nobody rated yet, is left out.</returns>
    public abstract Task<IReadOnlyDictionary<string, MailTrustRating>> GetMailTrustRatingsAsync(string dataSourceId, IReadOnlyCollection<string> mailIds, int ratingVersion, CancellationToken token);

    /// <summary>
    /// Stores what a model thought about a mail, replacing what was stored before.
    /// </summary>
    /// <param name="dataSourceId">The mailbox.</param>
    /// <param name="mailId">The id of the mail.</param>
    /// <param name="mailHash">The hash of the mail which the model saw.</param>
    /// <param name="ratingVersion">The version of the question which the model answered.</param>
    /// <param name="rating">What the model thought.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>True when the rating was stored, false when the mailbox no longer holds the mail.</returns>
    public abstract Task<bool> StoreMailTrustRatingAsync(string dataSourceId, string mailId, string mailHash, int ratingVersion, MailTrustRating rating, CancellationToken token);
}