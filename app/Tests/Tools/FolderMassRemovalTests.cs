using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Databases.VectorStore;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.Indexing;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks that a folder data source asks before it removes many files from the index at once.
/// </summary>
/// <remarks>
/// Checking out an old branch of a Git repository, or moving a subfolder, takes thousands of files
/// away within seconds. Removed from the index, every one of them is embedded again once it is back,
/// which takes hours and, with a cloud provider, money. The folder of these tests holds no file to
/// read but one image, which is skipped without the runtime, so a run reads nothing.
/// </remarks>
[TestFixture]
public sealed class FolderMassRemovalTests
{
    private const string DATA_SOURCE_ID = "7f3e4d5c-6b7a-4c8d-9e0f-1a2b3c4d5e6f";

    private const string EMBEDDING_ID = "8a7b6c5d-4e3f-4a1b-9c8d-7e6f5a4b3c21";

    private const string STORED_SOURCE_HASH = "STORED-SOURCE-HASH";

    private string testRoot = string.Empty;

    [SetUp]
    public void CreateTestRoot()
    {
        this.testRoot = Path.Combine(Path.GetTempPath(), $"ai-studio-mass-removal-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this.testRoot);
        File.WriteAllBytes(Path.Combine(this.testRoot, "photo.png"), [0x89, 0x50, 0x4E, 0x47]);
    }

    [TearDown]
    public void DeleteTestRoot()
    {
        if (Directory.Exists(this.testRoot))
            Directory.Delete(this.testRoot, true);
    }

    [Test]
    public async Task ManyVanishedFilesWaitForTheUser()
    {
        var manifest = this.CreateManifest(150);

        // Every removal from this vector store fails, so the run must not try one:
        var (outcome, statuses) = await this.RunAsync(CreateIndexer(), manifest, new NoVectorStoreClient("Test vector store", "Not available in tests."));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(IndexedRunOutcome.DONE), "Nothing can be done until the user decided.");
            Assert.That(manifest.Files, Has.Count.EqualTo(150), "The files stay in the index until the user agreed.");
            Assert.That(manifest.SourceHash, Is.EqualTo(STORED_SOURCE_HASH), "The stored hash tells which state of the folder the index holds.");
            Assert.That(statuses[^1].State, Is.EqualTo(DataSourceEmbeddingState.FAILED));
            Assert.That(statuses[^1].Attention, Is.EqualTo(DataSourceAttention.MASS_REMOVAL_PENDING), "The embeddings page asks the user.");
            Assert.That(statuses[^1].PendingRemovalCount, Is.EqualTo(150), "Agreeing hands this very number back.");
            Assert.That(statuses[^1].IndexedDocuments, Is.EqualTo(150), "The index still holds these files, and the page has to say so.");
            Assert.That(statuses[^1].LastError, Does.Contain("Git"));
        }
    }

    [Test]
    public async Task AnAgreedRemovalGoesAhead()
    {
        var indexer = CreateIndexer();
        var manifest = this.CreateManifest(150);
        var vectorStore = new MemoryVectorStore();

        await this.RunAsync(indexer, manifest, vectorStore);
        var noIndexStore = new NoIndexStoreClient("Test index store", "Not available in tests.");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await indexer.ApprovePendingRemovalAsync(noIndexStore, DATA_SOURCE_ID, 149, CancellationToken.None), Is.False, "The user read another number.");
            Assert.That(await indexer.ApprovePendingRemovalAsync(noIndexStore, DATA_SOURCE_ID, 150, CancellationToken.None), Is.True);
        }

        var (outcome, statuses) = await this.RunAsync(indexer, manifest, vectorStore);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(IndexedRunOutcome.DONE));
            Assert.That(manifest.Files, Is.Empty);
            Assert.That(statuses[^1].State, Is.EqualTo(DataSourceEmbeddingState.COMPLETED));
            Assert.That(statuses[^1].Attention, Is.EqualTo(DataSourceAttention.NONE));
        }
    }

    [Test]
    public async Task FewVanishedFilesAreRemovedRightAway()
    {
        var manifest = this.CreateManifest(IndexRemovalGuard.MIN_REMOVAL_COUNT - 1);

        var (outcome, statuses) = await this.RunAsync(CreateIndexer(), manifest, new MemoryVectorStore());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(IndexedRunOutcome.DONE));
            Assert.That(manifest.Files, Is.Empty, "Embedding a few files again costs next to nothing, so nobody is asked.");
            Assert.That(statuses[^1].State, Is.EqualTo(DataSourceEmbeddingState.COMPLETED));
        }
    }

    /// <summary>
    /// A few large files, such as books, take as long to embed again as hundreds of small ones.
    /// </summary>
    [Test]
    public async Task FewVanishedFilesWithManyChunksWaitForTheUser()
    {
        var manifest = this.CreateManifest(16, 40);

        var (outcome, statuses) = await this.RunAsync(CreateIndexer(), manifest, new NoVectorStoreClient("Test vector store", "Not available in tests."));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(IndexedRunOutcome.DONE));
            Assert.That(manifest.Files, Has.Count.EqualTo(16));
            Assert.That(statuses[^1].Attention, Is.EqualTo(DataSourceAttention.MASS_REMOVAL_PENDING));
            Assert.That(statuses[^1].PendingRemovalCount, Is.EqualTo(16), "The user agrees to the number of files.");
        }
    }

    [Test]
    public void OnlyFilesGoneFromTheDiskCount()
    {
        var deselected = Path.Combine(this.testRoot, "photo.png");
        var vanished = Path.Combine(this.testRoot, "report.md");

        Assert.That(FileSourceIndexer.GetVanishedFiles([deselected, vanished]), Is.EquivalentTo([vanished]), "A file which is still there left the data source since the user chose so, e.g. by a pattern.");
    }

    // A run which reads no file needs neither the runtime nor the chunker:
    private static FileSourceIndexer CreateIndexer() => new(new SettingsManager(NullLogger<SettingsManager>.Instance, null!), null!, null!, null!, NullLogger.Instance);

    /// <param name="vanishedFiles">How many files the index holds, all of them gone from the disk.</param>
    /// <param name="chunksPerFile">How many chunks the index holds of each file.</param>
    private DataSourceEmbeddingManifest CreateManifest(int vanishedFiles, int chunksPerFile = 4)
    {
        var manifest = new DataSourceEmbeddingManifest { SourceHash = STORED_SOURCE_HASH };
        for (var number = 1; number <= vanishedFiles; number++)
        {
            var file = Path.Combine(this.testRoot, $"report-{number}.md");
            manifest.Files[file] = new EmbeddedFileRecord("FINGERPRINT", 1024, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, chunksPerFile,
                RelativePath: Path.GetFileName(file), ParentFileId: IndexedDocumentIds.CreateParentId(DATA_SOURCE_ID, file));
        }

        return manifest;
    }

    private async Task<RunResult> RunAsync(FileSourceIndexer indexer, DataSourceEmbeddingManifest manifest, VectorStoreClient vectorStore)
    {
        var dataSource = new DataSourceLocalDirectory
        {
            Num = 1,
            Id = DATA_SOURCE_ID,
            Name = "Test folder",
            Type = DataSourceType.LOCAL_DIRECTORY,
            EmbeddingId = EMBEDDING_ID,
            ConfidenceLevel = ConfidenceLevel.LOW,
            Path = this.testRoot,
        };

        var statuses = new List<DataSourceEmbeddingStatus>();
        var embeddingProvider = new EmbeddingProvider(1, EMBEDDING_ID, "Test embeddings", LLMProviders.OPEN_AI, new("text-embedding-3-small", "text-embedding-3-small"));
        var settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);
        var context = new IndexedRunContext(
            dataSource,
            embeddingProvider,
            embeddingProvider.CreateProvider(),
            vectorStore,
            new NoIndexStoreClient("Test index store", "Not available in tests."),
            manifest,
            new RunShare(RunShare.DEFAULT_DURATION),
            new IndexingPass(new DataSourceRunSignature("TEST-EMBEDDING-SIGNATURE", string.Empty)),
            new PromptInjectionGuardService(null!, settingsManager, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance).BeginAction(),
            settingsManager,
            statuses.Add,
            NullLogger.Instance);

        var outcome = await indexer.ProcessAsync(context, DataSourceEmbeddingRefreshMode.HASH_CHECK, CancellationToken.None);
        return new(outcome, statuses);
    }

    private sealed record RunResult(IndexedRunOutcome Outcome, List<DataSourceEmbeddingStatus> Statuses);
}