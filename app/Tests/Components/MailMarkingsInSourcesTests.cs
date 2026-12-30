using AIStudio.Components;
using AIStudio.Tests.Tools.Databases;
using AIStudio.Tools;
using AIStudio.Tools.Databases;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging.Abstractions;

using MudBlazor;

using static AIStudio.Tests.Components.AppComponentRenderer;

namespace AIStudio.Tests.Components;

/// <summary>
/// Checks that the sources of an answer show which mails are important or encrypted, without asking the index again for every streamed chunk.
/// </summary>
[TestFixture]
public sealed class MailMarkingsInSourcesTests
{
    private const string MAILBOX_ID = "6a1f2b3c-4d5e-4f60-8a7b-9c0d1e2f3a4b";
    private const string OTHER_MAILBOX_ID = "1b2c3d4e-5f60-4718-9a2b-3c4d5e6f7a8b";
    private const string FOLDER = "Übersicht 日本";

    private static readonly CancellationToken TOKEN = CancellationToken.None;

    private readonly DatabaseClientProvider databaseClientProvider = new(null!, NullLoggerFactory.Instance);

    private TemporaryIndexStore store = null!;

    private AppComponentRenderer renderer = null!;

    /// <summary>
    /// How often somebody opened the index.
    /// </summary>
    private int readCount;

    private bool isIndexBroken;

    [OneTimeTearDown]
    public void DisposeProvider() => this.databaseClientProvider.Dispose();

    [SetUp]
    public async Task CreateMailboxesAsync()
    {
        this.readCount = 0;
        this.isIndexBroken = false;
        this.store = await TemporaryIndexStore.CreateAsync();
        foreach (var mailboxId in new[] { MAILBOX_ID, OTHER_MAILBOX_ID })
        {
            await this.store.Client.UpsertDataSourceAsync(mailboxId, "MAILBOX", "b0a4c4d2-1f3e-4f0a-8c9d-5a6b7c8d9e01", "signature", string.Empty, 3, TOKEN);
            await this.store.Client.UpsertMailFolderAsync(mailboxId, new MailFolderRecord(FOLDER, MailFolderSpecialUse.NONE, 1, null, null, null, null, null), TOKEN);
        }

        this.renderer = new(mailMarkings: new(this.databaseClientProvider) { OpenIndexAsync = this.OpenIndexAsync });
        this.renderer.UseMailboxes(MAILBOX_ID, OTHER_MAILBOX_ID);
    }

    [TearDown]
    public async Task DisposeMailboxesAsync()
    {
        await this.renderer.DisposeAsync();
        await this.store.DisposeAsync();
    }

    [Test]
    public async Task AnImportantAndAnEncryptedMailCarryTheirSymbols()
    {
        var html = await this.RenderAsync(await this.StoreMailAsync(MAILBOX_ID, 1, MailImportance.HIGH, MailEncryptionKind.PGP_MIME));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ShowsIcon(html, AppIcons.MAIL_IMPORTANCE_HIGH), Is.True);
            Assert.That(ShowsIcon(html, AppIcons.MAIL_ENCRYPTED), Is.True);
            Assert.That(this.Tooltips, Does.Contain("High importance").And.Contain("Encrypted (PGP)"));
        }
    }

    [Test]
    public async Task AnUnimportantMailCarriesItsSymbolOnly()
    {
        var html = await this.RenderAsync(await this.StoreMailAsync(MAILBOX_ID, 1, MailImportance.LOW));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ShowsIcon(html, AppIcons.MAIL_IMPORTANCE_LOW), Is.True);
            Assert.That(ShowsIcon(html, AppIcons.MAIL_ENCRYPTED), Is.False);
        }
    }

    [Test]
    public async Task AnyOtherSourceCarriesNone()
    {
        var html = await this.RenderAsync(
            await this.StoreMailAsync(MAILBOX_ID, 1),
            new("Mail, die der Index vergessen hat", SourceExtensions.CreateMailSourceUrl(MAILBOX_ID, "unknown"), SourceOrigin.TOOL),
            new("Bericht", "https://example.org/bericht", SourceOrigin.TOOL));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(html, Does.Not.Contain("source-entry-marking"));
            Assert.That(TextOf(html), Does.Contain("Mail, die der Index vergessen hat").And.Contain("Bericht"));
        }
    }

    [Test]
    public async Task EachMailIsAskedForOnlyOnceWhileAnAnswerStreams()
    {
        var firstMail = await this.StoreMailAsync(MAILBOX_ID, 1, MailImportance.HIGH);
        var secondMail = await this.StoreMailAsync(OTHER_MAILBOX_ID, 1, encryptionKind: MailEncryptionKind.SMIME);
        var plainMail = await this.StoreMailAsync(MAILBOX_ID, 2);
        var html = await this.renderer.RenderAsync<SourcesList>(ParametersOf(firstMail, plainMail), async () =>
        {
            var list = this.renderer.Find<SourcesList>().Single();
            for (var chunk = 0; chunk < 5; chunk++)
                await list.SetParametersAsync(ParameterView.FromDictionary(ParametersOf(firstMail, plainMail)));

            Assert.That(this.readCount, Is.EqualTo(1), "Nothing new, nothing to ask, not even for the mail without a marking.");

            await list.SetParametersAsync(ParameterView.FromDictionary(ParametersOf(firstMail, plainMail, secondMail)));
            Assert.That(this.readCount, Is.EqualTo(2));
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ShowsIcon(html, AppIcons.MAIL_IMPORTANCE_HIGH), Is.True, "The markings read before stay.");
            Assert.That(ShowsIcon(html, AppIcons.MAIL_ENCRYPTED), Is.True);
        }
    }

    [Test]
    public async Task ManyMailsAreReadTogether()
    {
        var mails = new List<Source>();
        for (var uid = 1; uid <= 30; uid++)
            mails.Add(await this.StoreMailAsync(uid % 2 is 0 ? MAILBOX_ID : OTHER_MAILBOX_ID, uid, MailImportance.HIGH));

        await this.RenderAsync([..mails]);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.readCount, Is.EqualTo(1));
            Assert.That(this.Tooltips.Count(tooltip => tooltip is "High importance"), Is.EqualTo(30));
        }
    }

    [Test]
    public async Task WithoutAnIndexTheListStillShows()
    {
        this.isIndexBroken = true;
        var html = await this.RenderAsync(await this.StoreMailAsync(MAILBOX_ID, 1, MailImportance.HIGH));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.readCount, Is.EqualTo(1));
            Assert.That(TextOf(html), Does.Contain("Mail 1"));
            Assert.That(html, Does.Contain("mud-link").And.Not.Contain("source-entry-marking"));
        }
    }

    [Test]
    public async Task NobodyAsksAboutTheMailsOfAMailboxWhichIsGone()
    {
        var mail = await this.StoreMailAsync(MAILBOX_ID, 1, MailImportance.HIGH);
        this.renderer.UseMailboxes(OTHER_MAILBOX_ID);
        var html = await this.RenderAsync(mail);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.readCount, Is.Zero);
            Assert.That(html, Does.Not.Contain("source-entry-marking"));
        }
    }

    private List<string?> Tooltips => this.renderer.Find<MudTooltip>().Select(tooltip => tooltip.Text).ToList();

    private static Dictionary<string, object?> ParametersOf(params Source[] sources) => new() { [nameof(SourcesList.Sources)] = sources.ToList() };

    private Task<string> RenderAsync(params Source[] sources) => this.renderer.RenderAsync<SourcesList>(ParametersOf(sources));

    /// <summary>
    /// Stores a mail in the index, and names it as an answer does.
    /// </summary>
    private async Task<Source> StoreMailAsync(string mailboxId, int uid, MailImportance importance = MailImportance.NORMAL, MailEncryptionKind encryptionKind = MailEncryptionKind.NONE)
    {
        var received = new DateTimeOffset(2026, 12, 29, 8, 0, 0, TimeSpan.Zero);
        var mail = new MailRecord(string.Empty, string.Empty, string.Empty, [], received, received, importance, encryptionKind, "mail-hash", received, [], [], [new MailLocationRecord(FOLDER, uid, new MailFlags(false, false, false))]);
        var mailId = await this.store.StoreMailAsync(mailboxId, $"{mailboxId}-{uid}", $"Mail {uid}", "Text", mail);
        return new($"Mail {uid}", SourceExtensions.CreateMailSourceUrl(mailboxId, mailId), SourceOrigin.TOOL);
    }

    private Task<IndexStoreClient> OpenIndexAsync(CancellationToken token)
    {
        Interlocked.Increment(ref this.readCount);
        return this.isIndexBroken ? throw new IOException("The index of the test does not open.") : Task.FromResult<IndexStoreClient>(this.store.Client);
    }
}