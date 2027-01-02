using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Mail.Trust;

using Microsoft.EntityFrameworkCore;

namespace AIStudio.Tests.Tools.Databases;

/// <summary>
/// Checks what the index tells about the senders of a mailbox, and how long it keeps what a model thought about a mail.
/// </summary>
/// <remarks>
/// The user of this mailbox is john@home.example. They wrote to jane@partner.example, and answered a fraudster once.
/// </remarks>
[TestFixture]
public sealed class MailTrustStoreTests
{
    private const string MAILBOX = "0c3f9b52-7d4e-4a1b-9e6f-2b8c5d7a1e40";
    private const string OTHER_MAILBOX = "5a1e9c37-2b4d-4e8f-a6c0-3d7b9e1f2a48";
    private const string INBOX = "INBOX";
    private const string SENT = "Sent";
    private const string DRAFTS = "Drafts";
    private const int VERSION = 1;

    private static readonly CancellationToken TOKEN = CancellationToken.None;
    private static readonly DateTimeOffset NOW = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly MailTrustRating RATING = new(MailTrustLevel.SUSPICIOUS, ["It asks for your password.", "It threatens with a deadline."], "My Provider", "a-model", NOW);

    private TemporaryIndexStore store = null!;
    private long nextUid;

    private IndexStoreClient Client => this.store.Client;

    [SetUp]
    public async Task CreateMailboxesAsync()
    {
        this.nextUid = 1;
        this.store = await TemporaryIndexStore.CreateAsync();
        foreach (var dataSourceId in new[] { MAILBOX, OTHER_MAILBOX })
        {
            await this.Client.UpsertDataSourceAsync(dataSourceId, "MAILBOX", "b0a4c4d2-1f3e-4f0a-8c9d-5a6b7c8d9e01", "signature", string.Empty, 3, TOKEN);
            await this.Client.UpsertMailFolderAsync(dataSourceId, new MailFolderRecord(INBOX, MailFolderSpecialUse.NONE, 1, null, null, null, null, null), TOKEN);
            await this.Client.UpsertMailFolderAsync(dataSourceId, new MailFolderRecord(SENT, MailFolderSpecialUse.SENT, 1, null, null, null, null, null), TOKEN);
            await this.Client.UpsertMailFolderAsync(dataSourceId, new MailFolderRecord(DRAFTS, MailFolderSpecialUse.DRAFTS, 1, null, null, null, null, null), TOKEN);
        }
    }

    [TearDown]
    public async Task DeleteMailboxesAsync() => await this.store.DisposeAsync();

    [Test]
    public async Task EachAddressCountsByWhoWroteToWhom()
    {
        await this.StoreAsync("received-1", INBOX, From("jane@partner.example", "Jane Doe"), To("john@home.example", "John"));
        await this.StoreAsync("received-2", INBOX, From("Jane@Partner.example", "Jane Doe"), To("john@home.example", "John"));
        await this.StoreAsync("sent", SENT, From("john@home.example", "John"), To("jane@partner.example", "Jane"), Cc("carol@partner.example", string.Empty));
        await this.StoreAsync("draft", DRAFTS, From("john@home.example", "John"), To("bob@never-sent.example", "Bob"));
        await this.StoreAsync("other-mailbox", SENT, OTHER_MAILBOX, From("john@home.example", "John"), To("dave@other.example", "Dave"));

        var uses = await this.Client.GetMailAddressUsesAsync(MAILBOX, TOKEN);

        Assert.That(
            uses.Select(use => use with { Address = use.Address.ToLowerInvariant() }),
            Is.EquivalentTo(new MailAddressUse[]
            {
                new("jane@partner.example", "Jane", 1, 0, 0),
                new("carol@partner.example", string.Empty, 1, 0, 0),
                new("john@home.example", "John", 0, 0, 1),
                new("jane@partner.example", "Jane Doe", 0, 2, 0),
            }),
            "Who only received a mail of the user together with them is no contact, a draft went nowhere, and another mailbox knows its own people.");
    }

    [Test]
    public async Task AnswersToAMailNameTheirRecipients()
    {
        await this.StoreAsync("answer", SENT, mail => mail with { InReplyTo = "phishing@evil.example" }, From("john@home.example", "John"), To("x@evil.example", string.Empty));
        await this.StoreAsync("later-answer", SENT, mail => mail with { InReplyTo = "other@evil.example", ReferenceMessageIds = ["phishing@evil.example", "other@evil.example"] }, From("john@home.example", "John"), To("y@evil.example", string.Empty));
        await this.StoreAsync("similar-id", SENT, mail => mail with { ReferenceMessageIds = ["more-phishing@evil.example"] }, From("john@home.example", "John"), To("z@evil.example", string.Empty));
        await this.StoreAsync("answer-of-others", INBOX, mail => mail with { InReplyTo = "phishing@evil.example" }, From("jane@partner.example", "Jane"), To("john@home.example", "John"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.Client.GetAnswerRecipientsAsync(MAILBOX, "phishing@evil.example", TOKEN), Is.EquivalentTo(new[] { "x@evil.example", "y@evil.example" }));
            Assert.That(await this.Client.GetAnswerRecipientsAsync(OTHER_MAILBOX, "phishing@evil.example", TOKEN), Is.Empty);
            Assert.That(await this.Client.GetAnswerRecipientsAsync(MAILBOX, string.Empty, TOKEN), Is.Empty, "A mail without a Message-ID has no answers, although every mail without an answer names none.");
        }
    }

    [Test]
    public async Task TheNewestHeaderBlocksComeFromOthers()
    {
        await this.StoreAsync("old", INBOX, mail => WithHeaders(mail, "old") with { ReceivedAtUtc = NOW.AddDays(-3) }, From("jane@partner.example", "Jane"));
        await this.StoreAsync("new", INBOX, mail => WithHeaders(mail, "new") with { ReceivedAtUtc = NOW.AddDays(-1) }, From("info@nothome.example", "Info"));
        await this.StoreAsync("middle", INBOX, mail => WithHeaders(mail, "middle") with { ReceivedAtUtc = NOW.AddDays(-2) }, From("bob@shop.example", "Bob"));
        await this.StoreAsync("colleague", INBOX, mail => WithHeaders(mail, "colleague"), From("carol@HOME.example", "Carol"));
        await this.StoreAsync("colleague-elsewhere", INBOX, mail => WithHeaders(mail, "colleague-elsewhere"), From("dave@mail.home.example", "Dave"));
        await this.StoreAsync("sent", SENT, mail => WithHeaders(mail, "sent"), From("john@freemail.example", "John"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.Client.GetReceivedHeaderBlocksAsync(MAILBOX, ["home.example"], 10, TOKEN), Is.EqualTo(new[] { "new", "middle", "old" }));
            Assert.That(await this.Client.GetReceivedHeaderBlocksAsync(MAILBOX, ["home.example"], 2, TOKEN), Is.EqualTo(new[] { "new", "middle" }));
            Assert.That(await this.Client.GetReceivedHeaderBlocksAsync(OTHER_MAILBOX, [], 10, TOKEN), Is.Empty);
        }
    }

    [Test]
    public async Task ARatingIsFoundAgain()
    {
        var mailId = await this.StoreAsync("mail", INBOX, From("x@evil.example", string.Empty));
        var otherMailId = await this.StoreAsync("other", INBOX, From("y@evil.example", string.Empty));

        var wasStored = await this.Client.StoreMailTrustRatingAsync(MAILBOX, mailId, "hash", VERSION, RATING, TOKEN);
        var ratings = await this.Client.GetMailTrustRatingsAsync(MAILBOX, [mailId, otherMailId], VERSION, TOKEN);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(wasStored, Is.True);
            Assert.That(ratings.Keys, Is.EqualTo(new[] { mailId }), "Nobody rated the other mail.");
            Assert.That(ratings[mailId] with { Reasons = [] }, Is.EqualTo(RATING with { Reasons = [] }));
            Assert.That(ratings[mailId].Reasons, Is.EqualTo(RATING.Reasons));
        }
    }

    [Test]
    public async Task ANewRatingReplacesTheEarlierOne()
    {
        var mailId = await this.StoreAsync("mail", INBOX, From("x@evil.example", string.Empty));
        await this.Client.StoreMailTrustRatingAsync(MAILBOX, mailId, "hash", VERSION, RATING, TOKEN);
        await this.Client.StoreMailTrustRatingAsync(MAILBOX, mailId, "hash", VERSION, RATING with { Level = MailTrustLevel.UNCLEAR, Reasons = [] }, TOKEN);

        var ratings = await this.Client.GetMailTrustRatingsAsync(MAILBOX, [mailId], VERSION, TOKEN);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ratings[mailId].Level, Is.EqualTo(MailTrustLevel.UNCLEAR));
            Assert.That(ratings[mailId].Reasons, Is.Empty);
        }
    }

    [Test]
    public async Task ARatingSurvivesIndexingItsMailAgain()
    {
        var mailId = await this.StoreAsync("mail", INBOX, From("x@evil.example", string.Empty));
        await this.Client.StoreMailTrustRatingAsync(MAILBOX, mailId, "hash", VERSION, RATING, TOKEN);

        // The same as indexing it with another embedding provider: the document and the mail are written once more.
        await this.StoreAsync("mail", INBOX, From("x@evil.example", string.Empty));

        Assert.That(await this.Client.GetMailTrustRatingsAsync(MAILBOX, [mailId], VERSION, TOKEN), Contains.Key(mailId));
    }

    [Test]
    public async Task ARatingOfSomethingElseDoesNotCount()
    {
        var changedMailId = await this.StoreAsync("changed", INBOX, From("x@evil.example", string.Empty));
        await this.Client.StoreMailTrustRatingAsync(MAILBOX, changedMailId, "hash of another content", VERSION, RATING, TOKEN);

        var oldQuestionMailId = await this.StoreAsync("old-question", INBOX, From("x@evil.example", string.Empty));
        await this.Client.StoreMailTrustRatingAsync(MAILBOX, oldQuestionMailId, "hash", VERSION - 1, RATING, TOKEN);

        var unknownLevelMailId = await this.StoreAsync("unknown-level", INBOX, From("x@evil.example", string.Empty));
        await this.Client.StoreMailTrustRatingAsync(MAILBOX, unknownLevelMailId, "hash", VERSION, RATING, TOKEN);
        await using (var context = this.store.CreateContext())
            await context.MailTrustRatings.Where(rating => rating.ParentFileId == unknownLevelMailId).ExecuteUpdateAsync(setters => setters.SetProperty(rating => rating.Level, "A_LEVEL_OF_THE_FUTURE"));

        Assert.That(await this.Client.GetMailTrustRatingsAsync(MAILBOX, [changedMailId, oldQuestionMailId, unknownLevelMailId], VERSION, TOKEN), Is.Empty);
    }

    [Test]
    public async Task ARatingGoesWithItsMail()
    {
        var mailId = await this.StoreAsync("mail", INBOX, From("x@evil.example", string.Empty));
        await this.Client.StoreMailTrustRatingAsync(MAILBOX, mailId, "hash", VERSION, RATING, TOKEN);
        await this.Client.DeleteFileAsync(MAILBOX, "mail:mail", TOKEN);

        await using var context = this.store.CreateContext();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await context.MailTrustRatings.CountAsync(), Is.Zero);
            Assert.That(await this.Client.StoreMailTrustRatingAsync(MAILBOX, mailId, "hash", VERSION, RATING, TOKEN), Is.False, "The mail went while the model was still reading it.");
        }
    }

    [Test]
    public async Task ARatingBelongsToItsMailbox()
    {
        var mailId = await this.StoreAsync("mail", INBOX, From("x@evil.example", string.Empty));
        await this.Client.StoreMailTrustRatingAsync(MAILBOX, mailId, "hash", VERSION, RATING, TOKEN);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.Client.GetMailTrustRatingsAsync(OTHER_MAILBOX, [mailId], VERSION, TOKEN), Is.Empty);
            Assert.That(await this.Client.StoreMailTrustRatingAsync(OTHER_MAILBOX, mailId, "hash", VERSION, RATING, TOKEN), Is.False);
        }
    }

    private Task<string> StoreAsync(string name, string folder, params MailAddressRecord[] addresses) => this.StoreAsync(name, folder, MAILBOX, addresses);

    private Task<string> StoreAsync(string name, string folder, Func<MailRecord, MailRecord> change, params MailAddressRecord[] addresses) => this.StoreAsync(name, folder, MAILBOX, change, addresses);

    private Task<string> StoreAsync(string name, string folder, string dataSourceId, params MailAddressRecord[] addresses) => this.StoreAsync(name, folder, dataSourceId, mail => mail, addresses);

    private Task<string> StoreAsync(string name, string folder, string dataSourceId, Func<MailRecord, MailRecord> change, MailAddressRecord[] addresses)
    {
        var location = new MailLocationRecord(folder, this.nextUid++, new MailFlags(true, false, false));
        var mail = new MailRecord(string.Empty, $"{name}@example.org", string.Empty, [], NOW, NOW, MailImportance.NORMAL, MailEncryptionKind.NONE, "hash", NOW, addresses, [], [location]);
        return this.store.StoreMailAsync(dataSourceId, name, name, name, change(mail));
    }

    private static MailRecord WithHeaders(MailRecord mail, string headerBlock) => mail with { Parts = [new MailPartRecord(MailPartKind.HEADERS, string.Empty, "text/rfc822-headers", 0, headerBlock, MailPartTextState.EXTRACTED)] };

    private static MailAddressRecord From(string address, string displayName) => new(MailAddressRole.FROM, address, displayName);

    private static MailAddressRecord To(string address, string displayName) => new(MailAddressRole.TO, address, displayName);

    private static MailAddressRecord Cc(string address, string displayName) => new(MailAddressRole.CC, address, displayName);
}