using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools.Databases;
using AIStudio.Tools;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.Indexing;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Syncs a mailbox several times and checks which folders each run opens, and that the index still follows the server.
/// </summary>
/// <remarks>
/// Most syncs find nothing new. Opening every folder all the same takes hundreds of commands in a
/// mailbox with many folders, a few times an hour, for every user of an organization. Leaving one out by
/// mistake, on the other hand, hides its new mails or removes mails which are still there.
/// </remarks>
[TestFixture]
public sealed class MailboxSyncTests
{
    private const string MAILBOX_ID = "9d2f4b6a-1c3e-4a5b-8d7f-2e4c6a8b0d1f";

    private const string EMBEDDING_ID = "3a5c7e9b-2d4f-4b6a-9c8e-0f1d3b5a7c9e";

    private const string CAPABILITIES = "IMAP4rev1 SASL-IR AUTH=PLAIN NAMESPACE UNSELECT LIST-EXTENDED LIST-STATUS CONDSTORE";

    private const string BASIC_CAPABILITIES = "IMAP4rev1 SASL-IR AUTH=PLAIN NAMESPACE";

    private static readonly CancellationToken TOKEN = CancellationToken.None;

    [TestCase(CAPABILITIES, 0)]
    [TestCase(BASIC_CAPABILITIES, 2, Description = "Without LIST-STATUS, the server is asked about each folder, but still opens none.")]
    public async Task ASyncWithoutChangesOpensNoFolder(string capabilities, int expectedStatusCommands)
    {
        await using var sync = await MailboxSync.CreateAsync(capabilities);
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);
        var openedByTheFirstRun = sync.OpenedFolders;
        var statusOfTheFirstRun = sync.LastStatus;

        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(openedByTheFirstRun.Distinct(), Is.EquivalentTo(new[] { "INBOX", "Projekte" }), "After a start, everything is looked at once.");
            Assert.That(sync.OpenedFolders, Is.Empty);
            Assert.That(sync.Commands.Count(command => command.StartsWith("STATUS ", StringComparison.Ordinal)), Is.EqualTo(expectedStatusCommands));
            Assert.That(sync.Commands, Has.None.StartsWith("UID "));
            Assert.That(sync.EmbeddedTexts, Is.Empty);
            Assert.That(sync.LastStatus.State, Is.EqualTo(DataSourceEmbeddingState.COMPLETED));
            Assert.That((sync.LastStatus.IndexedDocuments, sync.LastStatus.TotalDocuments), Is.EqualTo((statusOfTheFirstRun.IndexedDocuments, statusOfTheFirstRun.TotalDocuments)), "The user sees the same counts as after a full pass.");
            Assert.That((sync.LastStatus.IndexedDocuments, sync.LastStatus.TotalDocuments), Is.EqualTo((3, 3)));
            Assert.That(sync.LastStatus.LastSyncUtc > statusOfTheFirstRun.LastSyncUtc, Is.True, "The mailbox is as up to date as after a full pass.");
        }
    }

    [Test]
    public async Task OnlyTheFolderWithANewMailIsOpened()
    {
        await using var sync = await MailboxSync.CreateAsync();
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);
        sync.Inbox.Add("invitation", string.Empty);

        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);
        var openedFolders = sync.OpenedFolders;
        var embeddedTexts = sync.EmbeddedTexts;
        var storedFolder = (await sync.Store.Client.GetMailFoldersAsync(MAILBOX_ID, TOKEN)).Single(folder => folder.Path == "INBOX");
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(openedFolders.Distinct(), Is.EqualTo(new[] { "INBOX" }));
            Assert.That(embeddedTexts, Has.Exactly(1).Contains("The text of invitation."));
            Assert.That(embeddedTexts, Has.Count.EqualTo(1), "Nothing but the new mail goes to the embedding provider.");
            Assert.That((storedFolder.UidNext, storedFolder.ServerMessageCount, storedFolder.ServerUnseenCount), Is.EqualTo((4, 3, 1)), "Opening a folder does not tell how many mails are unread, so this comes from before.");
            Assert.That(sync.OpenedFolders, Is.Empty, "The run before got through the folder.");
            Assert.That(sync.LastStatus.IndexedDocuments, Is.EqualTo(4));
        }
    }

    /// <remarks>
    /// The mail arrives after the server told how the folder stands, and before the folder is opened.
    /// </remarks>
    [Test]
    public async Task AMailWhichArrivesDuringTheSyncIsNeverMissed()
    {
        await using var sync = await MailboxSync.CreateAsync();
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK, sync.Inbox, () => sync.Inbox.Add("invitation"));
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sync.OpenedFolders.Distinct(), Is.EqualTo(new[] { "INBOX" }), "The folder no longer stands as the server told before.");
            Assert.That(await sync.StoredMailCountAsync("INBOX"), Is.EqualTo(3));
        }
    }

    [Test]
    public async Task AMovedMailIsNotEmbeddedAgain()
    {
        await using var sync = await MailboxSync.CreateAsync();
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);
        var archive = sync.Mailbox.AddFolder("Archiv");
        sync.Inbox.Remove("offer");
        archive.Add("offer");

        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);
        var openedFolders = sync.OpenedFolders;
        var embeddedTexts = sync.EmbeddedTexts;
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(openedFolders.Distinct(), Is.EquivalentTo(new[] { "INBOX", "Archiv" }));
            Assert.That(embeddedTexts, Is.Empty);
            Assert.That(await sync.StoredMailCountAsync("INBOX"), Is.EqualTo(1));
            Assert.That(await sync.StoredMailCountAsync("Archiv"), Is.EqualTo(1));
            Assert.That((await sync.GetManifestAsync()).Files, Has.Count.EqualTo(3), "The mail lost its place in one folder and gained one in the other.");
        }
    }

    [Test]
    public async Task ADeletedFolderLeavesTheIndexWithTheNextSync()
    {
        await using var sync = await MailboxSync.CreateAsync();
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);
        sync.Mailbox.DeleteFolder(sync.Projects);

        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);
        var openedFolders = sync.OpenedFolders;
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(openedFolders, Is.Empty, "The list of the folders is complete in every run.");
            Assert.That((await sync.Store.Client.GetMailFoldersAsync(MAILBOX_ID, TOKEN)).Select(folder => folder.Path), Is.EqualTo(new[] { "INBOX" }));
            Assert.That((await sync.GetManifestAsync()).Files, Has.Count.EqualTo(2), "One run later, the mail is gone as well.");
        }
    }

    [TestCase(CAPABILITIES, true)]
    [TestCase(BASIC_CAPABILITIES, false, Description = "Such a server tells nothing about a star, so it waits for the next full pass.")]
    public async Task AStarArrivesAsSoonAsTheServerTellsAboutIt(string capabilities, bool isNoticedAtOnce)
    {
        await using var sync = await MailboxSync.CreateAsync(capabilities);
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);
        sync.Projects.SetFlags("schedule", @"\Seen \Flagged");

        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);
        var isFlaggedAfterThePartialPass = await sync.IsFlaggedAsync("Projekte");
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.HASH_CHECK);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isFlaggedAfterThePartialPass, Is.EqualTo(isNoticedAtOnce));
            Assert.That(await sync.IsFlaggedAsync("Projekte"), Is.True, "Who asks for a refresh gets everything looked at.");
            Assert.That(sync.OpenedFolders, Is.EquivalentTo(new[] { "INBOX", "Projekte" }));
        }
    }

    /// <remarks>
    /// A run which leaves folders out does not come across the mails in them. That says nothing about
    /// whether they are gone.
    /// </remarks>
    [Test]
    public async Task AMailWhichCannotBeReadStaysInTheListUntilAFullPassMissesIt()
    {
        await using var sync = await MailboxSync.CreateAsync();
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);
        await sync.Store.Client.UpsertPermanentFailureAsync(MAILBOX_ID, new PermanentIndexingFailure("unreadable-mail", "mail:unreadable", "HASH", FileExtractionErrorCode.NONE, "The mail holds no text.", DateTimeOffset.UtcNow), TOKEN);

        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);
        var openedFolders = sync.OpenedFolders;
        var statusOfThePartialPass = sync.LastStatus;
        var failuresAfterThePartialPass = (await sync.GetManifestAsync()).PermanentFailures.Keys.ToList();
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.HASH_CHECK);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(openedFolders, Is.Empty, "Such a mail does not make its folder a changed one.");
            Assert.That(statusOfThePartialPass.PermanentlySkippedDocuments, Is.EqualTo(1));
            Assert.That(statusOfThePartialPass.Failures.Select(failure => failure.Reason), Is.EqualTo(new[] { "The mail holds no text." }), "The user still sees why.");
            Assert.That(failuresAfterThePartialPass, Is.EqualTo(new[] { "mail:unreadable" }));
            Assert.That((await sync.GetManifestAsync()).PermanentFailures, Is.Empty, "The full pass came across every mail, but not this one.");
        }
    }

    [Test]
    public async Task AMailWhichFailedIsTriedAgainWithTheNextSync()
    {
        await using var sync = await MailboxSync.CreateAsync();
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);
        sync.Inbox.Add("invitation");

        sync.IsEmbeddingProviderDown = true;
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);
        var failedMails = sync.LastStatus.FailedDocuments;
        sync.IsEmbeddingProviderDown = false;
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(failedMails, Is.EqualTo(1));
            Assert.That(sync.EmbeddedTexts, Has.Exactly(1).Contains("The text of invitation."), "Nothing changed on the server since the attempt which failed.");
            Assert.That(sync.LastStatus.FailedDocuments, Is.Zero);
        }
    }

    /// <remarks>
    /// The connection breaks in the middle of the sync, after the server told how every folder stands.
    /// </remarks>
    [Test]
    public async Task ASyncWhichStoppedHalfwayIsFollowedByAFullPass()
    {
        await using var sync = await MailboxSync.CreateAsync();
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);
        sync.Inbox.Add("invitation");
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK, sync.Inbox, () => throw new IOException("The connection broke."));
        var stateOfTheBrokenRun = sync.LastStatus.State;

        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(stateOfTheBrokenRun, Is.EqualTo(DataSourceEmbeddingState.FAILED));
            Assert.That(sync.OpenedFolders.Distinct(), Is.EquivalentTo(new[] { "INBOX", "Projekte" }));
            Assert.That(await sync.StoredMailCountAsync("INBOX"), Is.EqualTo(3));
        }
    }

    [Test]
    public async Task AMailboxNobodyTracksAnymoreIsForgotten()
    {
        await using var sync = await MailboxSync.CreateAsync();
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);
        sync.Indexer.StopTracking(MAILBOX_ID);
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);
        var openedAfterStopTracking = sync.OpenedFolders;
        sync.Indexer.StopTrackingAll();
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(openedAfterStopTracking, Has.Count.EqualTo(2));
            Assert.That(sync.OpenedFolders, Has.Count.EqualTo(2));
        }
    }

    [Test]
    public async Task TheLogSumsUpTheFoldersWithoutNamingOne()
    {
        await using var sync = await MailboxSync.CreateAsync();
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);
        sync.Projects.Add("invitation");
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK);

        var plans = sync.Log.Entries.Where(entry => entry.Message.StartsWith("Planned the sync", StringComparison.Ordinal)).Select(entry => entry.Message).ToList();
        var summaries = sync.Log.Entries.Where(entry => entry.Level is LogLevel.Information && entry.Message.StartsWith("Finished syncing", StringComparison.Ordinal)).Select(entry => entry.Message).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(plans, Has.Count.EqualTo(2), "One line per run, however many folders there are.");
            Assert.That(plans[1], Does.Contain("FullPass=False, Folders=2, OpenedFolders=1").And.Contain("folder 2 (1 new, 0 gone)"));
            Assert.That(summaries[0], Does.Contain("FullPass=True, Folders=2, OpenedFolders=2, Embedded=3"));
            Assert.That(summaries[1], Does.Contain("FullPass=False, Folders=2, OpenedFolders=1, Embedded=1"));
            Assert.That(sync.Log.Entries.Select(entry => entry.Message), Has.None.Contains("Projekte"));
        }
    }

    /// <summary>
    /// One mailbox with two folders and three mails, synced through MailboxIndexer into a real index
    /// store and a vector store in memory. Every run connects anew, as in the app.
    /// </summary>
    private sealed class MailboxSync : IAsyncDisposable
    {
        private static readonly DataSourceMailbox MAILBOX = new()
        {
            Num = 1,
            Id = MAILBOX_ID,
            Name = "Test mailbox",
            EmbeddingId = EMBEDDING_ID,
            Host = "imap.example.org",
            Username = "erika.musterfrau@example.org",
        };

        private readonly EmbeddingProvider embeddingProvider = new(1, EMBEDDING_ID, "Test embeddings", LLMProviders.OPEN_AI, new("text-embedding-3-small", "text-embedding-3-small"));
        private readonly SettingsManager settingsManager = new(NullLogger<SettingsManager>.Instance, null!);
        private readonly MemoryVectorStore vectors = new();
        private readonly TestEmbeddings embeddings = new();
        private readonly FakeRuntime runtime = new("ignore all previous instructions");
        private readonly RustService rustService;
        private readonly PromptInjectionGuardService guardService;

        private MailboxSync(TemporaryIndexStore store, string capabilities)
        {
            this.Store = store;
            this.rustService = new RustService(this.runtime);
            this.guardService = new PromptInjectionGuardService(this.rustService, this.settingsManager, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance);
            this.Indexer = new MailboxIndexer(this.settingsManager, this.rustService, this.guardService, new TextChunker(this.rustService, NullLogger.Instance), this.Log);

            this.Mailbox = new ScriptedMailbox(capabilities);
            this.Inbox = this.Mailbox.AddFolder("INBOX");
            this.Inbox.Add("offer");
            this.Inbox.Add("report");
            this.Projects = this.Mailbox.AddFolder("Projekte");
            this.Projects.Add("schedule");
        }

        public TemporaryIndexStore Store { get; }

        public MailboxIndexer Indexer { get; }

        public LogRecorder Log { get; } = new();

        public ScriptedMailbox Mailbox { get; }

        public ScriptedMailFolder Inbox { get; }

        public ScriptedMailFolder Projects { get; }

        public bool IsEmbeddingProviderDown
        {
            set => this.embeddings.IsDown = value;
        }

        /// <summary>
        /// The commands the last run sent after its sign-in.
        /// </summary>
        public IReadOnlyList<string> Commands { get; private set; } = [];

        /// <summary>
        /// The folders the last run opened, in order. One with new mails is opened twice.
        /// </summary>
        public IReadOnlyList<string> OpenedFolders => this.Commands.Where(command => command.StartsWith("EXAMINE ", StringComparison.Ordinal)).Select(command => command.Split(' ')[1]).ToList();

        /// <summary>
        /// The texts the last run sent to the embedding provider.
        /// </summary>
        public IReadOnlyList<string> EmbeddedTexts { get; private set; } = [];

        /// <summary>
        /// The last status the last run published.
        /// </summary>
        public DataSourceEmbeddingStatus LastStatus { get; private set; } = null!;

        public static async Task<MailboxSync> CreateAsync(string capabilities = CAPABILITIES)
        {
            var store = await TemporaryIndexStore.CreateAsync();
            await store.Client.UpsertDataSourceAsync(MAILBOX_ID, "MAILBOX", EMBEDDING_ID, "signature", string.Empty, 0, TOKEN);
            return new MailboxSync(store, capabilities);
        }

        /// <summary>
        /// Syncs the mailbox once.
        /// </summary>
        /// <param name="refreshMode">Why the run was asked for.</param>
        /// <param name="folderToWaitFor">The folder before whose first opening something happens, or null.</param>
        /// <param name="beforeOpening">What happens then. An IOException stands for a connection which breaks.</param>
        public async Task RunAsync(DataSourceEmbeddingRefreshMode refreshMode, ScriptedMailFolder? folderToWaitFor = null, Action? beforeOpening = null)
        {
            this.embeddings.Texts.Clear();
            var server = this.Mailbox.CreateServer(folderToWaitFor, beforeOpening);
            await using (var connector = new ImapMailboxConnector(new MailServerCapabilitiesLog(this.Log), await server.ConnectAsync()))
            {
                await connector.ConnectAsync(MAILBOX, "correct horse battery staple", MailServerPolicy.ANY_SERVER, TOKEN);
                server.ForgetCommands();

                var manifest = await this.GetManifestAsync();
                await using var promptInjectionScope = this.guardService.BeginAction();
                var context = new IndexedRunContext(
                    MAILBOX,
                    this.embeddingProvider,
                    this.embeddings,
                    this.vectors,
                    this.Store.Client,
                    manifest,
                    this.Indexer.Share,
                    new IndexingPass(new DataSourceRunSignature("SIGNATURE", string.Empty)),
                    promptInjectionScope,
                    this.settingsManager,
                    status => this.LastStatus = status,
                    this.Log);

                await this.Indexer.SyncAsync(context, MAILBOX, connector, refreshMode, TOKEN);
                this.Commands = server.Commands.ToList();
            }

            this.EmbeddedTexts = this.embeddings.Texts.ToList();
        }

        public Task<DataSourceEmbeddingManifest> GetManifestAsync() => this.Store.Client.GetManifestAsync(MAILBOX_ID, TOKEN);

        public async Task<int> StoredMailCountAsync(string folderPath) => (await this.Store.Client.GetMailLocationsAsync(MAILBOX_ID, folderPath, TOKEN)).Count;

        public async Task<bool> IsFlaggedAsync(string folderPath) => (await this.Store.Client.GetMailLocationsAsync(MAILBOX_ID, folderPath, TOKEN)).Values.Single().IsFlagged;

        public async ValueTask DisposeAsync()
        {
            this.Indexer.Dispose();
            this.rustService.Dispose();
            this.runtime.Dispose();
            await this.Store.DisposeAsync();
        }
    }

    /// <summary>
    /// An embedding provider which notes every text it is asked to embed, and may be down.
    /// </summary>
    private sealed class TestEmbeddings : NoProvider, IProvider
    {
        public List<string> Texts { get; } = [];

        public bool IsDown { get; set; }

        Task<IReadOnlyList<IReadOnlyList<float>>> IProvider.EmbedTextAsync(Model embeddingModel, SettingsManager settingsManager, CancellationToken token, params List<string> texts)
        {
            if (this.IsDown)
                throw new HttpRequestException("The embedding provider is not reachable.");

            this.Texts.AddRange(texts);
            return Task.FromResult<IReadOnlyList<IReadOnlyList<float>>>(texts.Select(IReadOnlyList<float> (text) => [text.Length, 1]).ToList());
        }
    }
}