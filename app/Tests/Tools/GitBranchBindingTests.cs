using System.Text.Json;

using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools.Databases;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Databases.VectorStore;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.Indexing;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks that a folder data source keeps its Git repositories on the branch the index holds of each.
/// </summary>
/// <remarks>
/// Checking out an old branch takes thousands of files away within seconds, and switching back
/// brings them all again. Without the binding, both cost a run which removes and embeds them anew.
/// The folders of these tests hold no file to read but images, which are skipped without the
/// runtime, so a run reads nothing. The files the index holds of a repository are not on the disk,
/// as if they belonged to the branch which is not checked out.
/// </remarks>
[TestFixture]
public sealed class GitBranchBindingTests
{
    private const string DATA_SOURCE_ID = "3c4d5e6f-7a8b-4c9d-8e0f-1a2b3c4d5e6f";

    private const string EMBEDDING_ID = "8a7b6c5d-4e3f-4a1b-9c8d-7e6f5a4b3c21";

    private const string STORED_SOURCE_HASH = "STORED-SOURCE-HASH";

    private const string REPOSITORY = "app";

    private static readonly CancellationToken TOKEN = CancellationToken.None;

    private static readonly DateTimeOffset APPROVED_UTC = new(2026, 12, 19, 18, 0, 0, TimeSpan.Zero);

    private string testRoot = string.Empty;

    private TemporaryIndexStore store = null!;

    [SetUp]
    public async Task CreateFolderAsync()
    {
        this.testRoot = Path.Combine(Path.GetTempPath(), $"ai-studio-git-branches-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this.testRoot);
        await File.WriteAllBytesAsync(Path.Combine(this.testRoot, "photo.png"), [0x89, 0x50, 0x4E, 0x47]);

        this.store = await TemporaryIndexStore.CreateAsync();
        await this.store.Client.UpsertDataSourceAsync(DATA_SOURCE_ID, nameof(DataSourceType.LOCAL_DIRECTORY), EMBEDDING_ID, "signature", STORED_SOURCE_HASH, 3, TOKEN);
    }

    [TearDown]
    public async Task DeleteFolderAsync()
    {
        await this.store.DisposeAsync();
        if (Directory.Exists(this.testRoot))
            Directory.Delete(this.testRoot, true);
    }

    [Test]
    public void DataSourcesFromBeforeTheBindingKeepTheirBehavior()
    {
        var directory = JsonSerializer.Deserialize<DataSourceLocalDirectory>("{}", SettingsManager.JSON_OPTIONS);
        Assert.That(directory.PinGitBranches, Is.False, "An update must not change how a folder treats its repositories.");
    }

    [Test]
    public async Task ARepositorySeenForTheFirstTimeIsBoundToItsBranch()
    {
        await this.CreateRepositoryAsync(REPOSITORY, "ref: refs/heads/main");
        await this.CreateRepositoryAsync("tools/日本", "ref: refs/heads/feature/ä-ß");

        var (outcome, statuses) = await this.RunAsync(new DataSourceEmbeddingManifest(), new MemoryVectorStore());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(IndexedRunOutcome.DONE));
            Assert.That(statuses[^1].GitRepositories, Is.EquivalentTo(new[]
            {
                new DataSourceGitRepository(Path.Combine(this.testRoot, REPOSITORY), REPOSITORY, "main", "main", DataSourceGitRepositoryState.ON_INDEXED_BRANCH),
                new DataSourceGitRepository(Path.Combine(this.testRoot, "tools", "日本"), "tools/日本", "feature/ä-ß", "feature/ä-ß", DataSourceGitRepositoryState.ON_INDEXED_BRANCH),
            }), "The page lists every repository, not only those kept as indexed.");
            Assert.That(await this.GetRepositoriesAsync(), Is.EqualTo(new GitRepositoryRecord[]
            {
                new(REPOSITORY, "main", null),
                new("tools/日本", "feature/ä-ß", null),
            }), "The index stores each repository under its folder, with / between folders.");
        }
    }

    [Test]
    public async Task ADetachedHeadWaitsForABranch()
    {
        await this.CreateRepositoryAsync(REPOSITORY, "4b825dc642cb6eb9a060e54bf8d69288fbee4904");

        var (_, statuses) = await this.RunAsync(new DataSourceEmbeddingManifest(), new MemoryVectorStore());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(statuses[^1].GitRepositories, Is.EqualTo(new[]
            {
                new DataSourceGitRepository(Path.Combine(this.testRoot, REPOSITORY), REPOSITORY, null, null, DataSourceGitRepositoryState.NOT_BOUND_YET),
            }), "Without a binding, there is nothing to keep the repository on.");
            Assert.That(await this.GetRepositoriesAsync(), Is.Empty);
        }
    }

    [Test]
    public async Task ARepositoryOnAnotherBranchKeepsItsFilesInTheIndex()
    {
        await this.CreateRepositoryAsync(REPOSITORY, "ref: refs/heads/feature");
        await this.store.Client.UpsertGitRepositoryAsync(DATA_SOURCE_ID, new(REPOSITORY, "main", null), TOKEN);
        var manifest = this.CreateManifest(REPOSITORY, 150);

        // Every removal from this vector store fails, so the run must not try one:
        var (outcome, statuses) = await this.RunAsync(manifest, new NoVectorStoreClient("Test vector store", "Not available in tests."));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(IndexedRunOutcome.DONE));
            Assert.That(manifest.Files, Has.Count.EqualTo(150), "The files of the branch the index holds are out of reach, not gone.");
            Assert.That(statuses[^1].State, Is.EqualTo(DataSourceEmbeddingState.COMPLETED), "The rest of the folder is up to date.");
            Assert.That(statuses[^1].Attention, Is.EqualTo(DataSourceAttention.NONE), "Nothing is gone, so there is nothing to ask about.");
            Assert.That(statuses[^1].IndexedDocuments, Is.EqualTo(150), "A search still finds these files, and the page has to say so.");
            Assert.That(statuses[^1].GitRepositories, Is.EqualTo(new[]
            {
                new DataSourceGitRepository(Path.Combine(this.testRoot, REPOSITORY), REPOSITORY, "main", "feature", DataSourceGitRepositoryState.KEPT_OTHER_BRANCH),
            }));
            Assert.That(await this.GetRepositoriesAsync(), Is.EqualTo(new GitRepositoryRecord[] { new(REPOSITORY, "main", null) }), "The index still holds the files of main.");
        }
    }

    [Test]
    public async Task ARepositoryWhereGitIsAtWorkKeepsItsFilesInTheIndex()
    {
        await this.CreateRepositoryAsync(REPOSITORY, "ref: refs/heads/main");
        await File.WriteAllTextAsync(Path.Combine(this.testRoot, REPOSITORY, ".git", "index.lock"), string.Empty);
        var manifest = this.CreateManifest(REPOSITORY, 150);

        var (_, statuses) = await this.RunAsync(manifest, new NoVectorStoreClient("Test vector store", "Not available in tests."));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(manifest.Files, Has.Count.EqualTo(150), "The work tree may be half the one branch and half the other.");
            Assert.That(statuses[^1].GitRepositories.Single().State, Is.EqualTo(DataSourceGitRepositoryState.KEPT_GIT_AT_WORK));
            Assert.That(statuses[^1].GitRepositories.Single().IndexedBranch, Is.Null, "The repository was never bound.");
            Assert.That(await this.GetRepositoriesAsync(), Is.Empty, "A repository is bound once Git is done.");
        }
    }

    [Test]
    public async Task ARepositoryWhichHoldsTheWholeFolderPausesItsUpdates()
    {
        await this.CreateRepositoryAsync(string.Empty, "ref: refs/heads/feature");
        await this.store.Client.UpsertGitRepositoryAsync(DATA_SOURCE_ID, new(string.Empty, "main", null), TOKEN);
        var manifest = this.CreateManifest(string.Empty, 150);

        var (outcome, statuses) = await this.RunAsync(manifest, new NoVectorStoreClient("Test vector store", "Not available in tests."));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(IndexedRunOutcome.DONE), "Nothing is to be done until main is back.");
            Assert.That(manifest.Files, Has.Count.EqualTo(150));
            Assert.That(manifest.SourceHash, Is.EqualTo(STORED_SOURCE_HASH), "The stored hash tells which state of the folder the index holds.");
            Assert.That(statuses[^1].State, Is.EqualTo(DataSourceEmbeddingState.PAUSED), "Nothing went wrong, so the data source does not ask for attention.");
            Assert.That(statuses[^1].PauseReason, Is.EqualTo(DataSourceUpdatesPause.OTHER_GIT_BRANCH));
            Assert.That(statuses[^1].IndexedDocuments, Is.EqualTo(150));
            Assert.That(statuses[^1].GitRepositories.Single().RepositoryPath, Is.Empty);
        }
    }

    [Test]
    public async Task AFolderInsideARepositoryIsHeldWithIt()
    {
        await this.CreateRepositoryAsync(string.Empty, "ref: refs/heads/feature");
        await this.store.Client.UpsertGitRepositoryAsync(DATA_SOURCE_ID, new(string.Empty, "main", null), TOKEN);
        var documentsPath = Path.Combine(this.testRoot, "docs");
        Directory.CreateDirectory(documentsPath);

        var (_, statuses) = await this.RunAsync(this.CreateManifest("docs", 150), new NoVectorStoreClient("Test vector store", "Not available in tests."), documentsPath);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(statuses[^1].PauseReason, Is.EqualTo(DataSourceUpdatesPause.OTHER_GIT_BRANCH), "The folder shows the files of the branch checked out.");
            Assert.That(statuses[^1].GitRepositories.Single().WorkTreePath, Is.EqualTo(this.testRoot), "The repository lies around the folder of the data source.");
        }
    }

    [Test]
    public async Task IndexingTheBranchCheckedOutRemovesTheFilesWithoutAsking()
    {
        await this.CreateRepositoryAsync(REPOSITORY, "ref: refs/heads/feature");
        await this.store.Client.UpsertGitRepositoryAsync(DATA_SOURCE_ID, new(REPOSITORY, "main", APPROVED_UTC), TOKEN);
        var manifest = this.CreateManifest(REPOSITORY, 150);

        var (_, statuses) = await this.RunAsync(manifest, new MemoryVectorStore());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(manifest.Files, Is.Empty, "The user chose the branch checked out, and with it the removal of what main has alone.");
            Assert.That(statuses[^1].State, Is.EqualTo(DataSourceEmbeddingState.COMPLETED));
            Assert.That(statuses[^1].Attention, Is.EqualTo(DataSourceAttention.NONE));
            Assert.That(await this.GetRepositoriesAsync(), Is.EqualTo(new GitRepositoryRecord[] { new(REPOSITORY, "feature", null) }), "The choice is carried out, so the next switch is held again.");
        }
    }

    [Test]
    public async Task ARunWhichHoldsBackARemovalBindsNothing()
    {
        await this.CreateRepositoryAsync(REPOSITORY, "ref: refs/heads/main");
        var manifest = this.CreateManifest("moved", 150);

        var (_, statuses) = await this.RunAsync(manifest, new NoVectorStoreClient("Test vector store", "Not available in tests."));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(statuses[^1].Attention, Is.EqualTo(DataSourceAttention.MASS_REMOVAL_PENDING), "Files gone outside a repository are asked about as before.");
            Assert.That(statuses[^1].GitRepositories.Single().RepositoryPath, Is.EqualTo(REPOSITORY), "The page keeps showing the repositories while it asks.");
            Assert.That(await this.GetRepositoriesAsync(), Is.Empty, "The run changed nothing, so the index holds no branch of the repository yet.");
        }
    }

    [Test]
    public async Task WithoutTheBindingTheFilesOfAnotherBranchAreGone()
    {
        await this.CreateRepositoryAsync(REPOSITORY, "ref: refs/heads/feature");
        var manifest = this.CreateManifest(REPOSITORY, 150);

        var (_, statuses) = await this.RunAsync(manifest, new NoVectorStoreClient("Test vector store", "Not available in tests."), pinGitBranches: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(statuses[^1].Attention, Is.EqualTo(DataSourceAttention.MASS_REMOVAL_PENDING), "Nothing keeps the files of the branch the index holds.");
            Assert.That(statuses[^1].GitRepositories, Is.EqualTo(new[]
            {
                new DataSourceGitRepository(Path.Combine(this.testRoot, REPOSITORY), REPOSITORY, null, "feature", DataSourceGitRepositoryState.FOLLOWS_CHECKOUT),
            }), "The page lists the repository all the same, so the user learns about the binding.");
        }
    }

    [Test]
    public async Task WithoutTheBindingARunKeepsNoRepositoryAndStoresNoBranch()
    {
        await this.CreateRepositoryAsync(REPOSITORY, "ref: refs/heads/main");
        await File.WriteAllTextAsync(Path.Combine(this.testRoot, REPOSITORY, ".git", "index.lock"), string.Empty);

        var (outcome, statuses) = await this.RunAsync(new DataSourceEmbeddingManifest(), new MemoryVectorStore(), pinGitBranches: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(IndexedRunOutcome.DONE));
            Assert.That(statuses[^1].State, Is.EqualTo(DataSourceEmbeddingState.COMPLETED));
            Assert.That(statuses[^1].GitRepositories, Is.EqualTo(new[]
            {
                new DataSourceGitRepository(Path.Combine(this.testRoot, REPOSITORY), REPOSITORY, null, "main", DataSourceGitRepositoryState.FOLLOWS_CHECKOUT),
            }), "Without the binding, Git at work keeps nothing either.");
            Assert.That(await this.GetRepositoriesAsync(), Is.Empty, "The run changed the index, but a binding which only looks stores nothing.");
        }
    }

    [Test]
    public async Task ARepositoryKeepsItsBranchWhileTheRunCannotSeeIt()
    {
        await this.CreateRepositoryAsync(REPOSITORY, "ref: refs/heads/feature");
        await this.CreateRepositoryAsync($"{REPOSITORY}/lib", "ref: refs/heads/main");
        await this.store.Client.UpsertGitRepositoryAsync(DATA_SOURCE_ID, new(REPOSITORY, "main", null), TOKEN);
        await this.store.Client.UpsertGitRepositoryAsync(DATA_SOURCE_ID, new($"{REPOSITORY}/lib", "main", null), TOKEN);
        await this.store.Client.UpsertGitRepositoryAsync(DATA_SOURCE_ID, new("gone", "main", null), TOKEN);

        await this.RunAsync(new DataSourceEmbeddingManifest { SourceHash = STORED_SOURCE_HASH }, new MemoryVectorStore());

        Assert.That(await this.GetRepositoriesAsync(), Is.EqualTo(new GitRepositoryRecord[]
        {
            new(REPOSITORY, "main", null),
            new($"{REPOSITORY}/lib", "main", null),
        }), "The repository inside the held one stays bound, while the one whose folder is gone loses its entry.");
    }

    [Test]
    public async Task SwitchingTheBindingOffForgetsTheBranches()
    {
        await this.CreateRepositoryAsync(REPOSITORY, "ref: refs/heads/feature");
        await this.store.Client.UpsertGitRepositoryAsync(DATA_SOURCE_ID, new(REPOSITORY, "main", null), TOKEN);

        var (_, statuses) = await this.RunAsync(new DataSourceEmbeddingManifest { SourceHash = STORED_SOURCE_HASH }, new MemoryVectorStore(), pinGitBranches: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.GetRepositoriesAsync(), Is.Empty, "Switched on again, every repository is bound to the branch checked out by then.");
            Assert.That(statuses[^1].GitRepositories.Single().IndexedBranch, Is.Null, "The index holds whatever is checked out.");
        }
    }

    [Test]
    public async Task ARunTellsTheWatcherToListenForTheHeadOfEveryRepository()
    {
        await this.CreateRepositoryAsync(REPOSITORY, "ref: refs/heads/main");
        var gitDirectory = Path.Combine(this.testRoot, REPOSITORY, ".git");
        using var indexer = CreateWatchingIndexer(this.CreateDataSource());

        await this.RunAsync(new DataSourceEmbeddingManifest(), new MemoryVectorStore(), watchingIndexer: indexer);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(indexer.IsGitBranchEvent(DATA_SOURCE_ID, new FileSystemEventArgs(WatcherChangeTypes.Changed, gitDirectory, "HEAD")), Is.True);
            Assert.That(indexer.IsGitBranchEvent(DATA_SOURCE_ID, new FileSystemEventArgs(WatcherChangeTypes.Changed, Path.Combine(gitDirectory, "logs"), "HEAD")), Is.False);
            Assert.That(indexer.GetWatchedGitDirectories(DATA_SOURCE_ID), Is.Empty, "The watcher of the folder sees the Git folder of a repository inside it.");
        }

        await this.RunAsync(new DataSourceEmbeddingManifest(), new MemoryVectorStore(), pinGitBranches: false, watchingIndexer: indexer);
        Assert.That(indexer.IsGitBranchEvent(DATA_SOURCE_ID, new FileSystemEventArgs(WatcherChangeTypes.Changed, gitDirectory, "HEAD")), Is.False, "Without the binding, a switch of the branch is a change of files like any other.");
    }

    [Test]
    public async Task AFolderInsideARepositoryWatchesTheGitFolderAboveIt()
    {
        await this.CreateRepositoryAsync(REPOSITORY, "ref: refs/heads/main");
        var gitDirectory = Path.Combine(this.testRoot, REPOSITORY, ".git");
        var documentsPath = Path.Combine(this.testRoot, REPOSITORY, "docs");
        Directory.CreateDirectory(documentsPath);
        await File.WriteAllTextAsync(Path.Combine(gitDirectory, "index.lock"), string.Empty);
        using var indexer = CreateWatchingIndexer(this.CreateDataSource(documentsPath));

        await this.RunAsync(new DataSourceEmbeddingManifest { SourceHash = STORED_SOURCE_HASH }, new MemoryVectorStore(), documentsPath, watchingIndexer: indexer);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(indexer.GetWatchedGitDirectories(DATA_SOURCE_ID), Is.EqualTo(new[] { gitDirectory }));
            Assert.That(indexer.IsGitBranchEvent(DATA_SOURCE_ID, new RenamedEventArgs(WatcherChangeTypes.Renamed, gitDirectory, "index", "index.lock")), Is.True, "Once Git is done, the next run takes the folder in again.");
        }

        indexer.StopTracking(DATA_SOURCE_ID);
        Assert.That(indexer.GetWatchedGitDirectories(DATA_SOURCE_ID), Is.Empty);
    }

    [Test]
    public async Task ADataSourceWithoutAWatcherListensForNoBranches()
    {
        await this.CreateRepositoryAsync(REPOSITORY, "ref: refs/heads/main");
        using var indexer = new FileSourceIndexer(new SettingsManager(NullLogger<SettingsManager>.Instance, null!), null!, null!, null!, NullLogger.Instance);

        await this.RunAsync(new DataSourceEmbeddingManifest(), new MemoryVectorStore(), watchingIndexer: indexer);

        Assert.That(indexer.IsGitBranchEvent(DATA_SOURCE_ID, new FileSystemEventArgs(WatcherChangeTypes.Changed, Path.Combine(this.testRoot, REPOSITORY, ".git"), "HEAD")), Is.False, "With the automatic refresh switched off, nothing listens for changes.");
    }

    /// <summary>
    /// Creates a Git work tree with nothing but its HEAD and an image, which a run skips without reading it.
    /// </summary>
    private async Task CreateRepositoryAsync(string repositoryPath, string head)
    {
        var workTreePath = Path.Combine(this.testRoot, repositoryPath);
        Directory.CreateDirectory(Path.Combine(workTreePath, ".git"));
        await File.WriteAllTextAsync(Path.Combine(workTreePath, ".git", "HEAD"), $"{head}\n");
        await File.WriteAllBytesAsync(Path.Combine(workTreePath, "photo.png"), [0x89, 0x50, 0x4E, 0x47]);
    }

    private Task<IReadOnlyList<GitRepositoryRecord>> GetRepositoriesAsync() => this.store.Client.GetGitRepositoriesAsync(DATA_SOURCE_ID, TOKEN);

    private DataSourceEmbeddingManifest CreateManifest(string folder, int files)
    {
        var manifest = new DataSourceEmbeddingManifest { SourceHash = STORED_SOURCE_HASH };
        for (var number = 1; number <= files; number++)
        {
            var file = Path.Combine(this.testRoot, folder, $"report-{number}.md");
            manifest.Files[file] = new EmbeddedFileRecord("FINGERPRINT", 1024, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, 4,
                RelativePath: Path.GetFileName(file), ParentFileId: IndexedDocumentIds.CreateParentId(DATA_SOURCE_ID, file));
        }

        return manifest;
    }

    private DataSourceLocalDirectory CreateDataSource(string? folder = null, bool pinGitBranches = true) => new()
    {
        Num = 1,
        Id = DATA_SOURCE_ID,
        Name = "Test folder",
        Type = DataSourceType.LOCAL_DIRECTORY,
        EmbeddingId = EMBEDDING_ID,
        ConfidenceLevel = ConfidenceLevel.LOW,
        Path = folder ?? this.testRoot,
        PinGitBranches = pinGitBranches,
    };

    /// <summary>
    /// Creates an indexer which watches the data source, as with the automatic refresh switched on.
    /// </summary>
    private static FileSourceIndexer CreateWatchingIndexer(DataSourceLocalDirectory dataSource)
    {
        var indexer = new FileSourceIndexer(new SettingsManager(NullLogger<SettingsManager>.Instance, null!), null!, null!, null!, NullLogger.Instance);
        indexer.TrackChanges([dataSource], (_, _) => Task.CompletedTask, (_, _) => { });
        return indexer;
    }

    private async Task<RunResult> RunAsync(DataSourceEmbeddingManifest manifest, VectorStoreClient vectorStore, string? folder = null, bool pinGitBranches = true, FileSourceIndexer? watchingIndexer = null)
    {
        var dataSource = this.CreateDataSource(folder, pinGitBranches);
        var statuses = new List<DataSourceEmbeddingStatus>();
        var embeddingProvider = new EmbeddingProvider(1, EMBEDDING_ID, "Test embeddings", LLMProviders.OPEN_AI, new("text-embedding-3-small", "text-embedding-3-small"));
        var settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);
        var context = new IndexedRunContext(
            dataSource,
            embeddingProvider,
            embeddingProvider.CreateProvider(),
            vectorStore,
            this.store.Client,
            manifest,
            new RunShare(RunShare.DEFAULT_DURATION),
            new IndexingPass(new DataSourceRunSignature("TEST-EMBEDDING-SIGNATURE", string.Empty)),
            new PromptInjectionGuardService(null!, settingsManager, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance).BeginAction(),
            settingsManager,
            statuses.Add,
            NullLogger.Instance);

        // A run which reads no file needs neither the runtime nor the chunker:
        var indexer = watchingIndexer ?? new FileSourceIndexer(settingsManager, null!, null!, null!, NullLogger.Instance);
        var outcome = await indexer.ProcessAsync(context, DataSourceEmbeddingRefreshMode.HASH_CHECK, TOKEN);
        return new(outcome, statuses);
    }

    private sealed record RunResult(IndexedRunOutcome Outcome, List<DataSourceEmbeddingStatus> Statuses);
}