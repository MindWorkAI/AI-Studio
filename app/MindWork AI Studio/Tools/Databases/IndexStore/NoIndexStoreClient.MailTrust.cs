using AIStudio.Tools.Mail.Trust;

namespace AIStudio.Tools.Databases.IndexStore;

public sealed partial class NoIndexStoreClient
{
    public override Task<IReadOnlyList<MailAddressUse>> GetMailAddressUsesAsync(string dataSourceId, CancellationToken token) => Task.FromResult<IReadOnlyList<MailAddressUse>>([]);

    public override Task<IReadOnlyList<string>> GetAnswerRecipientsAsync(string dataSourceId, string messageId, CancellationToken token) => Task.FromResult<IReadOnlyList<string>>([]);

    public override Task<IReadOnlyList<string>> GetReceivedHeaderBlocksAsync(string dataSourceId, IReadOnlyCollection<string> ownDomains, int limit, CancellationToken token) => Task.FromResult<IReadOnlyList<string>>([]);

    public override Task<IReadOnlyDictionary<string, MailTrustRating>> GetMailTrustRatingsAsync(string dataSourceId, IReadOnlyCollection<string> mailIds, int ratingVersion, CancellationToken token) =>
        Task.FromResult<IReadOnlyDictionary<string, MailTrustRating>>(new Dictionary<string, MailTrustRating>());

    public override Task<bool> StoreMailTrustRatingAsync(string dataSourceId, string mailId, string mailHash, int ratingVersion, MailTrustRating rating, CancellationToken token) => Task.FromResult(false);
}