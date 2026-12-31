using System.Reflection;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools.Databases;
using AIStudio.Tools;
using AIStudio.Tools.Databases;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.Indexing;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks what the embedding service adds to a lease: whom it lets through, and that the user hears about a refused sign-in.
/// </summary>
/// <remarks>
/// No test here gets as far as a server, cf. MailboxLeaseTests for what happens there.
/// </remarks>
[TestFixture]
public sealed class MailboxLeaseServiceTests
{
    private const string MAILBOX_ID = "7c9e1a3b-5d7f-4b9d-8e2a-4c6e8f0a1b3d";

    private TemporaryIndexStore store = null!;
    private SettingsManager settings = null!;
    private DatabaseClientProvider databases = null!;
    private DataSourceEmbeddingService service = null!;

    private DataSourceRunQueue Queue => Field<DataSourceRunQueue>(this.service, "runQueue");

    [SetUp]
    public async Task SetUp()
    {
        this.store = await TemporaryIndexStore.CreateAsync();
        this.settings = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);
        this.settings.ConfigurationData.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_RAG_2024);
        this.settings.ConfigurationData.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_MAILBOXES_2026);
        this.settings.ConfigurationData.App.DataSourceIndexing.AutomaticRefresh = false;
        this.Configure(null);

        this.databases = new DatabaseClientProvider(null!, NullLoggerFactory.Instance);
        Field<Dictionary<DatabaseRole, DatabaseClient>>(this.databases, "clients").Add(DatabaseRole.INDEX_STORE, this.store.Client);
        var guard = new PromptInjectionGuardService(null!, this.settings, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance);
        this.service = new DataSourceEmbeddingService(this.settings, null!, this.databases, guard, null!, new ThreadSafeRandom(), NullLogger<DataSourceEmbeddingService>.Instance);
    }

    [TearDown]
    public async Task TearDown()
    {
        this.service.Dispose();
        this.databases.Dispose();
        await this.store.DisposeAsync();
    }

    /// <remarks>
    /// The run finds the refusal on record, so it signs in no more, but makes the row of the mailbox say so.
    /// </remarks>
    [Test]
    public async Task ARefusedSignInIsShownByARunUnlessTheUpdatesArePaused([Values] bool isPaused)
    {
        this.Configure(isPaused ? DateTimeOffset.UtcNow : null);
        await this.store.Client.UpsertMailboxAuthFailureAsync(MAILBOX_ID, new MailboxAuthFailure(DateTimeOffset.UtcNow, "Kennwort abgelehnt"), CancellationToken.None);
        var result = await this.UseConnectionAsync(MAILBOX_ID);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(MailboxLeaseStatus.SIGN_IN_REFUSED));
            Assert.That(this.Queue.TryDequeue(out _), Is.EqualTo(!isPaused));
        }
    }

    [Test]
    public async Task ABackupKeepsTheLeaseWaiting()
    {
        await using var pause = await this.service.PauseIndexingAsync(CancellationToken.None);
        var result = await this.UseConnectionAsync(MAILBOX_ID);

        Assert.That(result.Status, Is.EqualTo(MailboxLeaseStatus.BUSY), "A refused sign-in would write to the index store while it is copied.");
    }

    /// <remarks>
    /// The mailbox has a refused sign-in on record, so nobody asks a server either way.
    /// </remarks>
    [Test]
    public async Task ABackupKeepsAChangeWaiting()
    {
        await this.store.Client.UpsertMailboxAuthFailureAsync(MAILBOX_ID, new MailboxAuthFailure(DateTimeOffset.UtcNow, "Kennwort abgelehnt"), CancellationToken.None);
        MailboxLeaseResult<bool> resultDuringPause;
        await using (await this.service.PauseIndexingAsync(CancellationToken.None))
            resultDuringPause = await ChangeAsync();

        var resultAfterPause = await ChangeAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(resultDuringPause.Status, Is.EqualTo(MailboxLeaseStatus.BUSY));
            Assert.That(resultAfterPause.Status, Is.EqualTo(MailboxLeaseStatus.SIGN_IN_REFUSED));
            Assert.That(this.Queue.TryDequeue(out _), Is.True, "The row of the mailbox says so, as after a lease which only reads.");
        }

        return;

        Task<MailboxLeaseResult<bool>> ChangeAsync() => this.service.ChangeMailboxAsync<bool>(MAILBOX_ID, TimeSpan.FromMilliseconds(50), _ => throw new AssertionException("Nobody may get a connection."), CancellationToken.None);
    }

    [Test]
    public async Task AMailboxNobodyConfiguredIsNotAvailable()
    {
        var unknownResult = await this.UseConnectionAsync("0f2b4d6e-8a1c-4e3f-9b5d-7c9e1f3a5b7d");
        this.settings.ConfigurationData.App.EnabledPreviewFeatures.Remove(PreviewFeatures.PRE_MAILBOXES_2026);
        var switchedOffResult = await this.UseConnectionAsync(MAILBOX_ID);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(unknownResult.Status, Is.EqualTo(MailboxLeaseStatus.NOT_AVAILABLE));
            Assert.That(switchedOffResult.Status, Is.EqualTo(MailboxLeaseStatus.NOT_AVAILABLE));
        }
    }

    private Task<MailboxLeaseResult<bool>> UseConnectionAsync(string mailboxId) => this.service.UseMailboxConnectionAsync<bool>(mailboxId, TimeSpan.FromMilliseconds(50), _ => throw new AssertionException("Nobody may get a connection."), CancellationToken.None);

    private void Configure(DateTimeOffset? updatesPausedSinceUtc) => this.settings.ConfigurationData.Mailboxes =
    [
        new()
        {
            Num = 1,
            Id = MAILBOX_ID,
            Name = "Test mailbox",
            Host = "imap.example.org",
            Username = "erika.musterfrau@example.org",
            UpdatesPausedSinceUtc = updatesPausedSinceUtc,
        }
    ];

    private static T Field<T>(object instance, string name) => (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance)!;
}