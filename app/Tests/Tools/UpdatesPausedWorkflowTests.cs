using System.Reflection;

using AIStudio.Provider;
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

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks that the embedding service starts no run for a data source whose updates the user paused,
/// and how the updates go on, against a migrated SQLite store. Only the vector store is replaced, by
/// one which refuses new embeddings.
/// </summary>
/// <remarks>
/// The pause exists for the moment the files of a folder are about to change in bulk, e.g., while the
/// user checks out an old branch of a Git repository. A single run during that moment removes
/// thousands of files from the index, and embedding them again costs hours, and money at a cloud
/// provider.
/// </remarks>
[NonParallelizable]
public sealed class UpdatesPausedWorkflowTests
{
    private const string EMBEDDING_ID = "b0a4c4d2-1f3e-4f0a-8c9d-5a6b7c8d9e01";

    // Belongs to no embedding settings at all: a run would throw the stored index away for it.
    private const string STALE_SIGNATURE = "stale-signature";

    private const string HELD_REPOSITORY = "tools/ä-repo";

    private static readonly DateTimeOffset PAUSED_SINCE = new(2026, 12, 19, 9, 30, 0, TimeSpan.Zero);

    private static readonly TimeSpan TEST_TIMEOUT = TimeSpan.FromSeconds(10);

    private string testRoot = string.Empty;
    private TemporaryIndexStore store = null!;
    private SettingsManager settings = null!;
    private DatabaseClientProvider databases = null!;
    private DataSourceEmbeddingService service = null!;
    private RelocationVectorStore vectors = null!;
    private CancellationTokenSource lifetime = null!;

    private DataSourceRunQueue Queue => Field<DataSourceRunQueue>(this.service, "runQueue");

    private DataSourceLocalDirectory Source => (DataSourceLocalDirectory)this.settings.ConfigurationData.DataSources.Single();

    [SetUp]
    public async Task SetUp()
    {
        this.testRoot = Path.Combine(Path.GetTempPath(), $"ai-studio-updates-paused-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this.testRoot);
        this.store = await TemporaryIndexStore.CreateAsync();
        this.settings = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);
        this.settings.ConfigurationData.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_RAG_2024);
        this.settings.ConfigurationData.App.DataSourceIndexing.AutomaticRefresh = false;
        this.settings.ConfigurationData.EmbeddingProviders.Add(new EmbeddingProvider(1, EMBEDDING_ID, "Test embeddings", LLMProviders.OPEN_AI, new("text-embedding-3-small", "text-embedding-3-small")));
        this.vectors = new RelocationVectorStore();
        this.databases = new DatabaseClientProvider(null!, NullLoggerFactory.Instance);
        var clients = Field<Dictionary<DatabaseRole, DatabaseClient>>(this.databases, "clients");
        clients.Add(DatabaseRole.INDEX_STORE, this.store.Client);
        clients.Add(DatabaseRole.VECTOR_STORE, this.vectors);
        var guard = new PromptInjectionGuardService(null!, this.settings, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance);
        this.service = new DataSourceEmbeddingService(this.settings, null!, this.databases, guard, null!, new ThreadSafeRandom(), NullLogger<DataSourceEmbeddingService>.Instance);
        this.lifetime = new CancellationTokenSource();
        await this.SeedIndexAsync();
    }

    [TearDown]
    public async Task TearDown()
    {
        await this.lifetime.CancelAsync();
        this.service.Dispose();
        this.databases.Dispose();
        await this.store.DisposeAsync();
        this.lifetime.Dispose();
        Directory.Delete(this.testRoot, true);
    }

    [Test]
    public async Task APausedDataSourceGetsNoRunAndShowsWhatItsIndexHolds()
    {
        this.SetPaused(PAUSED_SINCE);

        await this.service.QueueDataSourceAsync(this.Source);

        var status = this.service.GetStatuses().Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Queue.TryDequeue(out _), Is.False, "No run may wait for a paused data source.");
            Assert.That(status.State, Is.EqualTo(DataSourceEmbeddingState.PAUSED));
            Assert.That(status.PauseReason, Is.EqualTo(DataSourceUpdatesPause.BY_USER));
            Assert.That(status.PausedSinceUtc, Is.EqualTo(PAUSED_SINCE));
            Assert.That(status.IndexedDocuments, Is.EqualTo(2), "The row shows what the index holds, without a run.");
            Assert.That(status.TotalDocuments, Is.EqualTo(2));
        }

        await this.AssertIndexUntouchedAsync();
    }

    [Test]
    public async Task APausedDataSourceListsTheGitRepositoriesItKeepsOnTheirBranch()
    {
        this.SetPinGitBranches(true);
        this.SetPaused(PAUSED_SINCE);
        var workTreePath = Path.Combine(this.Source.Path, "tools", "ä-repo");
        Directory.CreateDirectory(Path.Combine(workTreePath, ".git"));
        await File.WriteAllTextAsync(Path.Combine(workTreePath, ".git", "HEAD"), "ref: refs/heads/feature\n");
        await this.store.Client.UpsertGitRepositoryAsync(this.Source.Id, new(HELD_REPOSITORY, "main", null), CancellationToken.None);
        await this.store.Client.UpsertGitRepositoryAsync(this.Source.Id, new("gone", "main", null), CancellationToken.None);

        await this.service.QueueDataSourceAsync(this.Source);

        Assert.That(this.service.GetStatuses().Single().GitRepositories, Is.EqualTo(new[]
        {
            new DataSourceGitRepository(workTreePath, HELD_REPOSITORY, "main", "feature", DataSourceGitRepositoryState.KEPT_OTHER_BRANCH),
        }), "The user still sees which branch the index holds, while the repository whose folder is gone is left out.");
        await this.AssertIndexUntouchedAsync();
    }

    [Test]
    public async Task ARunQueuedBeforeThePauseDoesNotRun()
    {
        await this.service.QueueDataSourceAsync(this.Source);
        Assert.That(this.Queue.TryDequeue(out var request), Is.True);

        this.SetPaused(PAUSED_SINCE);
        await InvokeTask(this.service, "RunDataSourceAsync", request!.DataSourceId, request.RefreshMode, this.lifetime.Token).WaitAsync(TEST_TIMEOUT);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.service.GetStatuses().Single().State, Is.EqualTo(DataSourceEmbeddingState.PAUSED), "The row must not stay on queued, since no run comes.");
            Assert.That(this.Queue.TryDequeue(out _), Is.False, "The run must not leave a follow-up behind.");
        }

        await this.AssertIndexUntouchedAsync();
    }

    [Test]
    public async Task ResumingQueuesAHashCheck()
    {
        this.SetPaused(PAUSED_SINCE);
        await this.service.QueueDataSourceAsync(this.Source);

        this.SetPaused(null);
        await this.service.QueueDataSourceAsync(this.Source);

        var status = this.service.GetStatuses().Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Queue.TryDequeue(out var request), Is.True, "Resuming must catch up with what changed meanwhile.");
            Assert.That(request!.RefreshMode, Is.EqualTo(DataSourceEmbeddingRefreshMode.HASH_CHECK));
            Assert.That(status.State, Is.EqualTo(DataSourceEmbeddingState.QUEUED));
            Assert.That(status.PauseReason, Is.EqualTo(DataSourceUpdatesPause.NONE));
            Assert.That(status.PausedSinceUtc, Is.Null);
            Assert.That(status.IndexedDocuments, Is.EqualTo(2), "The row keeps the counts while it waits for the run.");
        }
    }

    [Test]
    public async Task ACopyFromBeforeThePauseGetsNoRunEither()
    {
        var copyFromBefore = this.Source;
        this.SetPaused(PAUSED_SINCE);

        await this.service.QueueDataSourceAsync(copyFromBefore);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Queue.TryDequeue(out _), Is.False, "The settings decide, not a copy which somebody passed along.");
            Assert.That(this.service.GetStatuses().Single().State, Is.EqualTo(DataSourceEmbeddingState.PAUSED));
        }
    }

    [Test]
    public async Task PausingTwiceKeepsTheTimeOfTheFirstPause()
    {
        this.SetPaused(PAUSED_SINCE);

        var changed = await DataSourceEditing.SetUpdatesPausedAsync(this.settings, this.service, this.Source.Id, true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(changed, Is.True);
            Assert.That(this.Source.UpdatesPausedSinceUtc, Is.EqualTo(PAUSED_SINCE), "The page says since when the index misses changes.");
            Assert.That(this.Queue.TryDequeue(out _), Is.False);
            Assert.That(this.service.GetStatuses().Single().State, Is.EqualTo(DataSourceEmbeddingState.PAUSED));
        }
    }

    [Test]
    public async Task PausingAndResumingThroughTheButtonsChangesOnlyThePause()
    {
        var before = this.Source;

        await DataSourceEditing.SetUpdatesPausedAsync(this.settings, this.service, before.Id, true);
        var paused = this.Source;
        await DataSourceEditing.SetUpdatesPausedAsync(this.settings, this.service, before.Id, false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(paused.UpdatesPausedSinceUtc, Is.Not.Null);
            Assert.That(paused with { UpdatesPausedSinceUtc = null }, Is.EqualTo(before), "Pausing must not change any other setting.");
            Assert.That(this.Source, Is.EqualTo(before), "Resuming restores the settings as they were.");
            Assert.That(this.Queue.TryDequeue(out var request), Is.True, "Resuming must catch up with what changed meanwhile.");
            Assert.That(request!.RefreshMode, Is.EqualTo(DataSourceEmbeddingRefreshMode.HASH_CHECK));
        }
    }

    [Test]
    public async Task AnUnknownDataSourceCannotBePaused()
    {
        var changed = await DataSourceEditing.SetUpdatesPausedAsync(this.settings, this.service, Guid.NewGuid().ToString(), true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(changed, Is.False);
            Assert.That(this.Source.UpdatesPausedSinceUtc, Is.Null);
        }
    }

    [Test]
    public async Task ChoosingTheBranchCheckedOutInARepositoryQueuesAHashCheck()
    {
        this.SetPinGitBranches(true);
        await this.store.Client.UpsertGitRepositoryAsync(this.Source.Id, new(HELD_REPOSITORY, "main", null), CancellationToken.None);

        var chosen = await this.service.IndexCheckedOutGitBranchAsync(this.Source.Id, HELD_REPOSITORY);

        var repository = (await this.store.Client.GetGitRepositoriesAsync(this.Source.Id, CancellationToken.None)).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(chosen, Is.True);
            Assert.That(repository.IndexedBranch, Is.EqualTo("main"), "The run binds whichever branch is checked out by then.");
            Assert.That(repository.SwitchApprovedUtc, Is.Not.Null, "The run removes the files gone with the switch without asking again.");
            Assert.That(this.Queue.TryDequeue(out var request), Is.True, "A run carries out the choice.");
            Assert.That(request!.RefreshMode, Is.EqualTo(DataSourceEmbeddingRefreshMode.HASH_CHECK));
        }
    }

    [TestCase(true, "tools/unknown")]
    [TestCase(false, HELD_REPOSITORY)]
    public async Task ChoosingTheBranchCheckedOutNeedsARepositoryKeptOnItsBranch(bool pinGitBranches, string repositoryPath)
    {
        this.SetPinGitBranches(pinGitBranches);
        await this.store.Client.UpsertGitRepositoryAsync(this.Source.Id, new(HELD_REPOSITORY, "main", null), CancellationToken.None);

        var chosen = await this.service.IndexCheckedOutGitBranchAsync(this.Source.Id, repositoryPath);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(chosen, Is.False);
            Assert.That(this.Queue.TryDequeue(out _), Is.False, "Nothing to carry out.");
            Assert.That(await this.store.Client.GetGitRepositoriesAsync(this.Source.Id, CancellationToken.None), Is.EqualTo(new GitRepositoryRecord[] { new(HELD_REPOSITORY, "main", null) }));
        }
    }

    private void SetPaused(DateTimeOffset? pausedSinceUtc) => this.settings.ConfigurationData.DataSources[0] = this.Source with { UpdatesPausedSinceUtc = pausedSinceUtc };

    private void SetPinGitBranches(bool pinGitBranches) => this.settings.ConfigurationData.DataSources[0] = this.Source with { PinGitBranches = pinGitBranches };

    /// <summary>
    /// Writes two files and an index which holds both of them, under a signature which no embedding settings produce.
    /// </summary>
    private async Task SeedIndexAsync()
    {
        var root = Path.Combine(this.testRoot, "repository");
        Directory.CreateDirectory(root);
        var source = new DataSourceLocalDirectory
        {
            Id = Guid.NewGuid().ToString(), Name = "Repository", Type = DataSourceType.LOCAL_DIRECTORY, Path = root,
            EmbeddingId = EMBEDDING_ID, ConfidenceLevel = ConfidenceLevel.NONE, MaxChunkTokenLength = 512, ChunkOverlapTokenLength = 100,
            FilePatterns = "*.md", ExcludePatterns = string.Empty, OutboundDataRestriction = OutboundDataRestriction.UNRESTRICTED,
        };
        this.settings.ConfigurationData.DataSources.Add(source);

        await this.store.Client.UpsertDataSourceAsync(source.Id, source.Type.ToString(), EMBEDDING_ID, STALE_SIGNATURE, "stored-source-hash", 3, CancellationToken.None);
        foreach (var name in new[] { "notes.md", "report.md" })
        {
            var path = Path.Combine(root, name);
            await File.WriteAllTextAsync(path, "Already indexed report");
            var file = new FileInfo(path);
            var embeddedAt = DateTimeOffset.UtcNow.AddDays(-10);
            await this.store.Client.UpsertFileAsync(source.Id, new EmbeddingStateFile(IndexedDocumentIds.CreateParentId(source.Id, path), path, file.Name, name, "md", $"fingerprint-{name}", file.Length,
                new DateTimeOffset(file.CreationTimeUtc), new DateTimeOffset(file.LastWriteTimeUtc), embeddedAt, 1), CancellationToken.None);
        }
    }

    private async Task AssertIndexUntouchedAsync()
    {
        var state = await this.store.Client.GetDataSourceStateAsync(this.Source.Id, CancellationToken.None);
        var manifest = await this.store.Client.GetManifestAsync(this.Source.Id, CancellationToken.None);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(state?.EmbeddingSignature, Is.EqualTo(STALE_SIGNATURE), "Preparing a run would have thrown the stored index away.");
            Assert.That(manifest.Files.Keys, Has.Count.EqualTo(2));
            Assert.That(this.vectors.DeletedStores, Is.Zero);
            Assert.That(this.vectors.DeletedDocuments, Is.Zero);
            Assert.That(this.vectors.InsertedBatches, Is.Zero);
        }
    }

    private static T Field<T>(object instance, string name) => (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance)!;

    private static Task InvokeTask(object instance, string name, params object[] arguments) =>
        (Task)instance.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(instance, arguments)!;
}