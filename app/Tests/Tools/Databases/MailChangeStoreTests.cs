using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;

namespace AIStudio.Tests.Tools.Databases;

/// <summary>
/// Checks how the index follows the mails which AI Studio itself changed on the server.
/// </summary>
/// <remarks>
/// A mail which lies nowhere is hidden from every search, and deleted by a later sync. So a moved
/// mail must never lie nowhere, not even for a moment.
/// </remarks>
[TestFixture]
public sealed class MailChangeStoreTests
{
    private const string DATA_SOURCE_ID = "3e7a1c94-5b2d-4f8e-a6c0-9d1b2e3f4a5c";
    private const string OTHER_DATA_SOURCE_ID = "8b4d2f61-0c9e-4a37-b5d8-7e6f5a4b3c2d";
    private const string INBOX = "INBOX";
    private const string ARCHIVE = "Archiv/Prüfung März";

    private static readonly DateTimeOffset RECEIVED = new(2026, 9, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly CancellationToken TOKEN = CancellationToken.None;

    private TemporaryIndexStore store = null!;

    private IndexStoreClient Client => this.store.Client;

    [SetUp]
    public async Task CreateMailboxesAsync()
    {
        this.store = await TemporaryIndexStore.CreateAsync();
        foreach (var dataSourceId in new[] { DATA_SOURCE_ID, OTHER_DATA_SOURCE_ID })
        {
            await this.Client.UpsertDataSourceAsync(dataSourceId, "MAILBOX", "b0a4c4d2-1f3e-4f0a-8c9d-5a6b7c8d9e01", "signature", string.Empty, 3, TOKEN);
            foreach (var folderPath in new[] { INBOX, ARCHIVE })
                await this.Client.UpsertMailFolderAsync(dataSourceId, new MailFolderRecord(folderPath, MailFolderSpecialUse.NONE, 7, null, null, null, null, null), TOKEN);
        }
    }

    [TearDown]
    public async Task DeleteMailboxesAsync() => await this.store.DisposeAsync();

    [Test]
    public async Task AMovedMailIsNeverAnOrphanAndKeepsItsFlags()
    {
        var offerId = await this.StoreMailAsync("offer", At(INBOX, 1, new(true, true, false)));
        var reportId = await this.StoreMailAsync("report", At(INBOX, 2, new(false, false, true)));
        var scheduleId = await this.StoreMailAsync("schedule", At(INBOX, 3));

        await this.Client.MoveMailLocationsAsync(DATA_SOURCE_ID, INBOX, ARCHIVE, new Dictionary<long, long> { [1] = 41, [2] = 40, [99] = 42 }, TOKEN);

        var inbox = await this.Client.GetMailLocationsAsync(DATA_SOURCE_ID, INBOX, TOKEN);
        var archive = await this.Client.GetMailLocationsAsync(DATA_SOURCE_ID, ARCHIVE, TOKEN);
        var orphans = await this.Client.GetOrphanedMailsAsync(DATA_SOURCE_ID, DateTimeOffset.UtcNow.AddMinutes(1), TOKEN);
        var found = await this.Client.QueryMailsAsync(DATA_SOURCE_ID, new MailFilter { FolderPaths = [ARCHIVE] }, 0, int.MaxValue, TOKEN);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(inbox.Keys, Is.EqualTo(new long[] { 3 }));
            Assert.That(archive, Is.EquivalentTo(new Dictionary<long, MailFlags> { [40] = new(false, false, true), [41] = new(true, true, false) }), "UID 99 was never in the index, so nothing is made up for it.");
            Assert.That(orphans, Is.Empty);
            Assert.That(found, Is.EquivalentTo(new[] { offerId, reportId }).And.Not.Contain(scheduleId));
        }
    }

    [Test]
    public async Task ANewUidWhichTheIndexHoldsForAnotherMailMovesOver()
    {
        var offerId = await this.StoreMailAsync("offer", At(INBOX, 1));
        await this.StoreMailAsync("report", At(ARCHIVE, 5));

        await this.Client.MoveMailLocationsAsync(DATA_SOURCE_ID, INBOX, ARCHIVE, new Dictionary<long, long> { [1] = 5 }, TOKEN);

        var places = await this.Client.GetMailPlacesAsync(DATA_SOURCE_ID, [offerId], TOKEN);
        var orphans = await this.Client.GetOrphanedMailsAsync(DATA_SOURCE_ID, DateTimeOffset.UtcNow.AddMinutes(1), TOKEN);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(places.Single().Locations, Is.EqualTo(new[] { At(ARCHIVE, 5) }));
            Assert.That(orphans, Is.EqualTo(new[] { "mail:report" }), "The server gave the UID to another mail, so the old one is no longer there.");
        }
    }

    [Test]
    public async Task ManyMailsMoveAtOnce()
    {
        const int MAIL_COUNT = 600;
        for (var uid = 1; uid <= MAIL_COUNT; uid++)
            await this.StoreMailAsync($"mail {uid}", At(INBOX, uid));

        await this.Client.MoveMailLocationsAsync(DATA_SOURCE_ID, INBOX, ARCHIVE, Enumerable.Range(1, MAIL_COUNT).ToDictionary(uid => (long)uid, uid => 1000L + uid), TOKEN);

        var archive = await this.Client.GetMailLocationsAsync(DATA_SOURCE_ID, ARCHIVE, TOKEN);
        Assert.That(archive.Keys.Order(), Is.EqualTo(Enumerable.Range(1001, MAIL_COUNT).Select(uid => (long)uid)));
    }

    [Test]
    public async Task MailsOnlyMoveIntoAnotherStoredFolder()
    {
        await this.StoreMailAsync("offer", At(INBOX, 1));
        var newUids = new Dictionary<long, long> { [1] = 2 };

        using (Assert.EnterMultipleScope())
        {
            await Assert.ThatAsync(() => this.Client.MoveMailLocationsAsync(DATA_SOURCE_ID, INBOX, INBOX, newUids, TOKEN), Throws.ArgumentException);
            await Assert.ThatAsync(() => this.Client.MoveMailLocationsAsync(DATA_SOURCE_ID, INBOX, "Archiv/ł", newUids, TOKEN), Throws.InvalidOperationException.With.Message.Not.Contain("ł"), "Folder names can tell a lot about a person, and the message may end up in the log.");
            Assert.That((await this.Client.GetMailLocationsAsync(DATA_SOURCE_ID, INBOX, TOKEN)).Keys, Is.EqualTo(new long[] { 1 }));
        }
    }

    [Test]
    public async Task ThePlacesOfAMailComeWithItsFlagsAndItsAge()
    {
        var offerId = await this.StoreMailAsync("offer", At(INBOX, 9, new(true, false, false)), At(ARCHIVE, 4, new(false, true, false)));
        var reportId = await this.StoreMailAsync("report", At(INBOX, 2));
        var strangerId = await this.store.StoreMailAsync(OTHER_DATA_SOURCE_ID, "stranger", "Angebot", "Text", Mail(At(INBOX, 1)));

        var places = await this.Client.GetMailPlacesAsync(DATA_SOURCE_ID, [reportId, strangerId, offerId, "no such mail", reportId], TOKEN);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(places.Select(place => place.MailId), Is.EqualTo(new[] { reportId, offerId }), "In the order they were asked for, each once, and none of another mailbox.");
            Assert.That(places[^1].Locations, Is.EqualTo(new[] { At(ARCHIVE, 4, new(false, true, false)), At(INBOX, 9, new(true, false, false)) }));
            Assert.That(places.Select(place => place.ReceivedAtUtc), Is.All.EqualTo(RECEIVED));
        }
    }

    [Test]
    public async Task AMailWithoutAPlaceIsStillKnownButLiesNowhere()
    {
        var offerId = await this.StoreMailAsync("offer", At(INBOX, 1));
        await this.Client.RemoveMailLocationsAsync(DATA_SOURCE_ID, INBOX, [1], TOKEN);

        var places = await this.Client.GetMailPlacesAsync(DATA_SOURCE_ID, [offerId], TOKEN);
        var knownIds = await this.Client.GetKnownMailIdsAsync(DATA_SOURCE_ID, [offerId, "no such mail"], TOKEN);
        var knownIdsElsewhere = await this.Client.GetKnownMailIdsAsync(OTHER_DATA_SOURCE_ID, [offerId], TOKEN);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(places, Is.Empty);
            Assert.That(knownIds, Is.EquivalentTo(new[] { offerId }), "It can be linked again without embedding it.");
            Assert.That(knownIdsElsewhere, Is.Empty);
        }
    }

    /// <remarks>
    /// The names contain the wildcards of SQL, and one folder only begins like the renamed one.
    /// </remarks>
    [Test]
    public async Task AFolderKeepsItsMailsAndItsSyncUnderAnotherName()
    {
        const string INSIDE = ARCHIVE + "/100%_日本";
        const string SIMILAR = ARCHIVE + "_2";
        var inside = new MailFolderRecord(INSIDE, MailFolderSpecialUse.NONE, 8, 12, 345, 6, 1, RECEIVED);
        foreach (var folder in new[] { inside, inside with { Path = SIMILAR } })
            await this.Client.UpsertMailFolderAsync(DATA_SOURCE_ID, folder, TOKEN);

        var offerId = await this.StoreMailAsync("offer", At(ARCHIVE, 1), At(INSIDE, 2, new(true, false, true)), At(SIMILAR, 3));
        await this.store.StoreMailAsync(OTHER_DATA_SOURCE_ID, "stranger", "Angebot", "Text", Mail(At(ARCHIVE, 4)));

        await this.Client.RenameMailFolderAsync([DATA_SOURCE_ID], new(ARCHIVE, "Archiv/Ablage", '/'), TOKEN);

        var folders = await this.Client.GetMailFoldersAsync(DATA_SOURCE_ID, TOKEN);
        var otherFolders = await this.Client.GetMailFoldersAsync(OTHER_DATA_SOURCE_ID, TOKEN);
        var places = await this.Client.GetMailPlacesAsync(DATA_SOURCE_ID, [offerId], TOKEN);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(folders.Select(folder => folder.Path), Is.EquivalentTo(new[] { INBOX, "Archiv/Ablage", "Archiv/Ablage/100%_日本", SIMILAR }));
            Assert.That(folders.Single(folder => folder.Path.EndsWith("日本", StringComparison.Ordinal)), Is.EqualTo(inside with { Path = "Archiv/Ablage/100%_日本" }), "The next sync has nothing to do.");
            Assert.That(places.Single().Locations, Is.EquivalentTo(new[] { At("Archiv/Ablage", 1), At("Archiv/Ablage/100%_日本", 2, new(true, false, true)), At(SIMILAR, 3) }));
            Assert.That(otherFolders.Select(folder => folder.Path), Is.EquivalentTo(new[] { INBOX, ARCHIVE }), "Only the mailboxes of the account share the folder.");
        }
    }

    [Test]
    public async Task EveryMailboxOfAnAccountFollowsARenamedFolder()
    {
        await this.Client.DeleteMailFolderAsync(OTHER_DATA_SOURCE_ID, INBOX, TOKEN);

        var rename = new MailFolderRename(ARCHIVE, "Archiv/Ablage", '/');
        await this.Client.RenameMailFolderAsync([DATA_SOURCE_ID, OTHER_DATA_SOURCE_ID, "no such mailbox"], rename, TOKEN);
        await this.Client.RenameMailFolderAsync([DATA_SOURCE_ID, OTHER_DATA_SOURCE_ID], rename, TOKEN);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await this.Client.GetMailFoldersAsync(DATA_SOURCE_ID, TOKEN)).Select(folder => folder.Path), Is.EquivalentTo(new[] { INBOX, "Archiv/Ablage" }));
            Assert.That((await this.Client.GetMailFoldersAsync(OTHER_DATA_SOURCE_ID, TOKEN)).Select(folder => folder.Path), Is.EqualTo(new[] { "Archiv/Ablage" }));
        }
    }

    [Test]
    public async Task AFolderTheServerNoLongerHasGivesWayToARenamedOne()
    {
        await this.Client.UpsertMailFolderAsync(DATA_SOURCE_ID, new MailFolderRecord("Archiv/Ablage", MailFolderSpecialUse.NONE, 5, null, null, null, null, null), TOKEN);
        var offerId = await this.StoreMailAsync("offer", At(ARCHIVE, 1));
        await this.StoreMailAsync("report", At("Archiv/Ablage", 1));

        await this.Client.RenameMailFolderAsync([DATA_SOURCE_ID], new(ARCHIVE, "Archiv/Ablage", '/'), TOKEN);

        var folders = await this.Client.GetMailFoldersAsync(DATA_SOURCE_ID, TOKEN);
        var places = await this.Client.GetMailPlacesAsync(DATA_SOURCE_ID, [offerId], TOKEN);
        var orphans = await this.Client.GetOrphanedMailsAsync(DATA_SOURCE_ID, DateTimeOffset.UtcNow.AddMinutes(1), TOKEN);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(folders.Single(folder => folder.Path == "Archiv/Ablage").UidValidity, Is.EqualTo(7));
            Assert.That(places.Single().Locations, Is.EqualTo(new[] { At("Archiv/Ablage", 1) }));
            Assert.That(orphans, Is.EqualTo(new[] { "mail:report" }), "The next sync decides about it, as about every mail of a folder which is gone.");
        }
    }

    private Task<string> StoreMailAsync(string name, params MailLocationRecord[] locations) => this.store.StoreMailAsync(DATA_SOURCE_ID, name, "Angebot für die Prüfung", "Text", Mail(locations));

    private static MailLocationRecord At(string folderPath, long uid, MailFlags flags = default) => new(folderPath, uid, flags);

    private static MailRecord Mail(params MailLocationRecord[] locations) => new(
        string.Empty,
        string.Empty,
        string.Empty,
        [],
        RECEIVED,
        RECEIVED,
        MailImportance.NORMAL,
        MailEncryptionKind.NONE,
        "hash",
        RECEIVED,
        [],
        [],
        locations);
}