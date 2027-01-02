using AIStudio.Tools.Mail;
using AIStudio.Tools.Mail.Trust;

using Microsoft.EntityFrameworkCore;

namespace AIStudio.Tools.Databases.IndexStore;

public sealed partial class SqliteIndexStoreClientImplementation
{
    private const string SENT_FOLDER = nameof(MailFolderSpecialUse.SENT);
    private const string HEADERS_KIND = nameof(MailPartKind.HEADERS);

    private static readonly string[] OWN_FOLDERS = [SENT_FOLDER, nameof(MailFolderSpecialUse.DRAFTS)];

    public override Task<IReadOnlyList<MailAddressUse>> GetMailAddressUsesAsync(string dataSourceId, CancellationToken token) => Task.Run<IReadOnlyList<MailAddressUse>>(async () =>
    {
        await using var context = this.CreateContext();
        var sentMailIds = SentMails(context, dataSourceId).Select(mail => mail.ParentFileId);
        var receivedMailIds = ReceivedMails(context, dataSourceId).Select(mail => mail.ParentFileId);

        var sentTo = await CountAddressesAsync(context.MailAddresses.Where(address => RECIPIENT_ROLES.Contains(address.Role) && sentMailIds.Contains(address.ParentFileId)), token);
        var sentFrom = await CountAddressesAsync(context.MailAddresses.Where(address => address.Role == FROM_ROLE && sentMailIds.Contains(address.ParentFileId)), token);
        var receivedFrom = await CountAddressesAsync(context.MailAddresses.Where(address => address.Role == FROM_ROLE && receivedMailIds.Contains(address.ParentFileId)), token);

        return
        [
            ..sentTo.Select(address => new MailAddressUse(address.Key, address.DisplayName, address.Count, 0, 0)),
            ..sentFrom.Select(address => new MailAddressUse(address.Key, address.DisplayName, 0, 0, address.Count)),
            ..receivedFrom.Select(address => new MailAddressUse(address.Key, address.DisplayName, 0, address.Count, 0)),
        ];
    }, token);

    public override Task<IReadOnlyList<string>> GetAnswerRecipientsAsync(string dataSourceId, string messageId, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(messageId))
            return Task.FromResult<IReadOnlyList<string>>([]);

        // The Message-IDs of the References header stand in one text, separated by spaces:
        var separatedMessageId = $" {messageId} ";
        return Task.Run<IReadOnlyList<string>>(async () =>
        {
            await using var context = this.CreateContext();
            var answerIds = SentMails(context, dataSourceId)
                .Where(mail => mail.InReplyTo == messageId || (" " + mail.ReferenceMessageIds + " ").Contains(separatedMessageId))
                .Select(mail => mail.ParentFileId);

            return await context.MailAddresses
                .AsNoTracking()
                .Where(address => RECIPIENT_ROLES.Contains(address.Role) && answerIds.Contains(address.ParentFileId))
                .Select(address => address.Address)
                .ToListAsync(token);
        }, token);
    }

    public override Task<IReadOnlyList<string>> GetReceivedHeaderBlocksAsync(string dataSourceId, IReadOnlyCollection<string> ownDomains, int limit, CancellationToken token)
    {
        if (limit <= 0)
            return Task.FromResult<IReadOnlyList<string>>([]);

        return Task.Run<IReadOnlyList<string>>(async () =>
        {
            await using var context = this.CreateContext();
            var mails = ownDomains.Aggregate(ReceivedMails(context, dataSourceId), LeaveOutSendersOf);
            var headerBlocks = await mails
                .OrderByDescending(mail => mail.ReceivedAtUtc)
                .Take(limit)
                .Select(mail => mail.Parts.Where(part => part.Kind == HEADERS_KIND).Select(part => part.Text).FirstOrDefault())
                .ToListAsync(token);

            return headerBlocks.OfType<string>().ToList();
        }, token);
    }

    public override async Task<IReadOnlyDictionary<string, MailTrustRating>> GetMailTrustRatingsAsync(string dataSourceId, IReadOnlyCollection<string> mailIds, int ratingVersion, CancellationToken token)
    {
        if (mailIds.Count is 0)
            return new Dictionary<string, MailTrustRating>();

        var wantedIds = mailIds.ToArray();
        await using var context = this.CreateContext();
        var ratings = await context.MailTrustRatings
            .AsNoTracking()
            .Where(rating => wantedIds.Contains(rating.ParentFileId) && rating.RatingVersion == ratingVersion)
            .Join(
                context.MailMessages.Where(mail => mail.DataSourceId == dataSourceId),
                rating => new { rating.ParentFileId, rating.MailHash },
                mail => new { mail.ParentFileId, mail.MailHash },
                (rating, _) => rating)
            .ToListAsync(token);

        //
        // A level which only a newer version knows says nothing here. Any level in its place would be a guess, so the mail
        // counts as not rated, and the user may have it rated again:
        //
        var knownRatings = new Dictionary<string, MailTrustRating>(StringComparer.Ordinal);
        foreach (var rating in ratings)
            if (EnumNames<MailTrustLevel>.Find(rating.Level) is { } level)
                knownRatings[rating.ParentFileId] = new(level, rating.Reasons.Split('\n', StringSplitOptions.RemoveEmptyEntries), rating.ProviderName, rating.ModelName, rating.RatedAtUtc);

        return knownRatings;
    }

    public override async Task<bool> StoreMailTrustRatingAsync(string dataSourceId, string mailId, string mailHash, int ratingVersion, MailTrustRating rating, CancellationToken token)
    {
        await using var context = this.CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync(token);
        if (!await context.MailMessages.AnyAsync(mail => mail.ParentFileId == mailId && mail.DataSourceId == dataSourceId, token))
            return false;

        var entity = await context.MailTrustRatings.FirstOrDefaultAsync(stored => stored.ParentFileId == mailId, token);
        if (entity is null)
        {
            entity = new MailTrustRatingEntity { ParentFileId = mailId };
            context.MailTrustRatings.Add(entity);
        }

        entity.MailHash = mailHash;
        entity.RatingVersion = ratingVersion;
        entity.Level = rating.Level.ToString();
        entity.Reasons = string.Join('\n', rating.Reasons);
        entity.ProviderName = rating.ProviderName;
        entity.ModelName = rating.ModelName;
        entity.RatedAtUtc = rating.RatedAtUtc;

        await context.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return true;
    }

    /// <summary>
    /// Leaves out the mails which came from a domain, or from one below it.
    /// </summary>
    private static IQueryable<MailMessageEntity> LeaveOutSendersOf(IQueryable<MailMessageEntity> mails, string domain)
    {
        // Without the last percent sign, the pattern finds a text only at the end of an address:
        var atDomain = ToContainsPattern($"@{domain}")[..^1];
        var belowDomain = ToContainsPattern($".{domain}")[..^1];
        return mails.Where(mail => !mail.Addresses.Any(address => address.Role == FROM_ROLE && (EF.Functions.Like(address.Address, atDomain, LIKE_ESCAPE) || EF.Functions.Like(address.Address, belowDomain, LIKE_ESCAPE))));
    }

    private static IQueryable<MailMessageEntity> SentMails(IndexStoreDbContext context, string dataSourceId) => context.MailMessages
        .AsNoTracking()
        .Where(mail => mail.DataSourceId == dataSourceId && mail.Locations.Any(location => location.Folder!.SpecialUse == SENT_FOLDER));

    private static IQueryable<MailMessageEntity> ReceivedMails(IndexStoreDbContext context, string dataSourceId) => context.MailMessages
        .AsNoTracking()
        .Where(mail => mail.DataSourceId == dataSourceId && mail.OrphanedAtUtc == null && !mail.Locations.Any(location => OWN_FOLDERS.Contains(location.Folder!.SpecialUse)));

    private static async Task<IReadOnlyList<MailCountGroup>> CountAddressesAsync(IQueryable<MailAddressEntity> addresses, CancellationToken token)
    {
        var counts = await addresses
            .GroupBy(address => new { address.Address, address.DisplayName })
            .Select(group => new { group.Key.Address, group.Key.DisplayName, Count = group.LongCount() })
            .ToListAsync(token);

        return counts.Select(count => new MailCountGroup(count.Address, count.DisplayName, count.Count)).ToList();
    }
}