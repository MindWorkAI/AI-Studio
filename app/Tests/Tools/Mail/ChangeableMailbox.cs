using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools.Databases;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.Indexing;
using AIStudio.Tools.Services.MailboxChanges;

using Microsoft.Extensions.Logging;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// A synced mailbox whose mails can be changed as in the app: with the index, the journal, and a scripted mail server.
/// </summary>
/// <remarks>
/// It takes mails of any age, unless a test says otherwise, so no test depends on today's date.
/// </remarks>
internal sealed class ChangeableMailbox : IAsyncDisposable
{
    /// <summary>
    /// What a server offers which moves mails in a single step.
    /// </summary>
    public const string WITH_MOVE = MailboxSync.CAPABILITIES + " MOVE UIDPLUS";

    /// <summary>
    /// What a server offers which copies mails, and removes them from their old folder afterward.
    /// </summary>
    public const string WITHOUT_MOVE = MailboxSync.CAPABILITIES + " UIDPLUS";

    private static readonly CancellationToken TOKEN = CancellationToken.None;

    private readonly TemporaryProvenanceStore store;
    private readonly ServiceLog log = new();

    private ChangeableMailbox(MailboxSync sync, TemporaryProvenanceStore store)
    {
        this.Sync = sync;
        this.store = store;
        this.Access = new(sync);
        this.Service = new(this.Access, _ => Task.FromResult<IndexStoreClient>(sync.Store.Client), _ => Task.FromResult(this.HasJournal ? store.Client : (ProvenanceStoreClient?)null), this.log);
    }

    public MailboxSync Sync { get; }

    public SyncedMailboxAccess Access { get; }

    public MailboxChangeService Service { get; }

    public ProvenanceStoreClient Journal => this.store.Client;

    /// <summary>
    /// The chat the changes are made in.
    /// </summary>
    public Guid ChatId { get; } = Guid.NewGuid();

    public LogRecorder Log => this.log;

    /// <summary>
    /// Whether AI Studio can note the changes.
    /// </summary>
    public bool HasJournal { get; set; } = true;

    /// <summary>
    /// Sets up the mailbox. Nothing is in the index yet, cf. SyncAsync.
    /// </summary>
    /// <param name="capabilities">What the server offers.</param>
    /// <param name="mailCount">How many mails lie in the inbox besides the two which are always there. They are unread, and their names are "mail 0" and so on.</param>
    /// <param name="changeShare">After which time a change gives the connection back, or null for the time the app grants.</param>
    /// <param name="movedMailPeriod">For how long the index remembers a mail which lies nowhere, or null for the time of the app.</param>
    public static async Task<ChangeableMailbox> CreateAsync(string capabilities = WITH_MOVE, int mailCount = 0, TimeSpan? changeShare = null, TimeSpan? movedMailPeriod = null)
    {
        var sync = await MailboxSync.CreateAsync(capabilities, movedMailPeriod, changeShare: changeShare);
        sync.Configured = sync.Configured!.Value with { MaxAge = MailboxMaxAge.ALL };
        for (var number = 0; number < mailCount; number++)
            sync.Inbox.Add($"mail {number}", string.Empty);

        return new(sync, await TemporaryProvenanceStore.CreateAsync());
    }

    /// <summary>
    /// Changes the settings of the mailbox.
    /// </summary>
    /// <param name="change">Takes the settings, and returns the new ones.</param>
    public void Configure(Func<DataSourceMailbox, DataSourceMailbox> change) => this.Sync.Configured = change(this.Sync.Configured!.Value);

    /// <summary>
    /// Syncs the mailbox once, as at the interval.
    /// </summary>
    public Task SyncAsync() => this.Sync.RunAsync(DataSourceEmbeddingRefreshMode.HASH_CHECK);

    /// <summary>
    /// Changes mails.
    /// </summary>
    /// <param name="action">What becomes of them.</param>
    /// <param name="mailIds">The mails.</param>
    /// <param name="sourceFolderPaths">The folders they were picked from, or null.</param>
    /// <param name="reportProgress">Learns how far the change has got.</param>
    /// <param name="stopToken">Stops the change.</param>
    public Task<MailboxChangeOutcome> ChangeAsync(MailChangeAction action, IReadOnlyList<string> mailIds, IReadOnlyCollection<string>? sourceFolderPaths = null, Action<MailboxChangeProgress>? reportProgress = null, CancellationToken stopToken = default) =>
        this.Service.ChangeAsync(this.Request(action, mailIds, sourceFolderPaths), reportProgress, stopToken);

    /// <summary>
    /// Tells what a change would do.
    /// </summary>
    /// <param name="action">What becomes of the mails.</param>
    /// <param name="mailIds">The mails.</param>
    /// <param name="sourceFolderPaths">The folders they were picked from, or null.</param>
    public async Task<MailboxChangePreview> PreviewAsync(MailChangeAction action, IReadOnlyList<string> mailIds, IReadOnlyCollection<string>? sourceFolderPaths = null) =>
        await this.Service.PreviewAsync(this.Sync.Configured!.Value, this.Request(action, mailIds, sourceFolderPaths), TOKEN) ?? throw new AssertionException("The index is not there.");

    /// <summary>
    /// Finds a change of the chat which the user can undo.
    /// </summary>
    /// <param name="outcome">What came of the change.</param>
    public async Task<MailboxChangeOverview> GetOverviewAsync(MailboxChangeOutcome outcome) => (await this.Service.GetChangesAsync(this.ChatId, TOKEN)).Single(overview => overview.Change.Id == outcome.ChangeId);

    /// <summary>
    /// Undoes a change.
    /// </summary>
    /// <param name="outcome">What came of the change.</param>
    public async Task<MailboxChangeOutcome> UndoAsync(MailboxChangeOutcome outcome) =>
        await this.Service.UndoAsync((await this.GetOverviewAsync(outcome)).Change) ?? throw new AssertionException("The change is being undone already.");

    private MailboxChangeRequest Request(MailChangeAction action, IReadOnlyList<string> mailIds, IReadOnlyCollection<string>? sourceFolderPaths) => new(this.ChatId, MailboxSync.MAILBOX_ID, action, mailIds, sourceFolderPaths);

    /// <summary>
    /// Finds the ids of mails by their subjects, in this order.
    /// </summary>
    /// <param name="subjects">The subjects.</param>
    public async Task<IReadOnlyList<string>> FindMailsAsync(params string[] subjects)
    {
        var mailIds = await this.GetAllMailIdsAsync();
        var idsBySubject = (await this.Sync.Store.Client.GetMailSummariesAsync(MailboxSync.MAILBOX_ID, mailIds, TOKEN)).ToDictionary(mail => mail.Subject, mail => mail.MailId, StringComparer.Ordinal);
        return subjects.Select(subject => idsBySubject[subject]).ToList();
    }

    /// <summary>
    /// Finds the ids of every mail the index holds in a folder.
    /// </summary>
    /// <param name="folderPath">The path of the folder.</param>
    public async Task<IReadOnlyList<string>> GetMailIdsInAsync(string folderPath) => (await this.Sync.Store.Client.GetMailPlacesAsync(MailboxSync.MAILBOX_ID, await this.GetAllMailIdsAsync(), TOKEN))
        .Where(mail => mail.Locations.Any(location => location.FolderPath == folderPath))
        .Select(mail => mail.MailId)
        .ToList();

    private async Task<IReadOnlyList<string>> GetAllMailIdsAsync() => (await this.Sync.GetManifestAsync()).Files.Keys.Select(key => IndexedDocumentIds.CreateParentId(MailboxSync.MAILBOX_ID, key)).ToList();

    /// <summary>
    /// Whether the index holds in every folder exactly those mails which lie there on the server, with their flags.
    /// </summary>
    /// <param name="folders">The folders.</param>
    public async Task AssertIndexFitsAsync(params ScriptedMailFolder[] folders)
    {
        foreach (var folder in folders)
        {
            var stored = await this.Sync.Store.Client.GetMailLocationsAsync(MailboxSync.MAILBOX_ID, folder.Name, TOKEN);
            var expected = folder.Mails.ToDictionary(mail => mail.Uid, mail => new MailFlags(mail.Flags.Contains(@"\Seen"), mail.Flags.Contains(@"\Flagged"), mail.Flags.Contains(@"\Answered")));
            Assert.That(stored, Is.EquivalentTo(expected), $"The index knows how the folder '{folder.Name}' stands.");
        }
    }

    /// <summary>
    /// Whether the next sync finds nothing to do, and asks nobody.
    /// </summary>
    public async Task AssertSyncFindsNothingAsync()
    {
        await this.SyncAsync();
        Assert.That(this.Sync.EmbeddedTexts, Is.Empty, "Nothing is embedded again.");
        Assert.That(this.Sync.LastStatus.Attention, Is.EqualTo(DataSourceAttention.NONE), "The user is not asked whether mails may go.");
    }

    public async ValueTask DisposeAsync()
    {
        await this.store.DisposeAsync();
        await this.Sync.DisposeAsync();
    }

    private sealed class ServiceLog : LogRecorder, ILogger<MailboxChangeService>;
}