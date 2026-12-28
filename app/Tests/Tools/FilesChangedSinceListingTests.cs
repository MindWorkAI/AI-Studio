using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.Indexing;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks what a run does with files which change after it listed them, and before it reads them.
/// </summary>
/// <remarks>
/// Checking out another branch of a Git repository changes hundreds of files at once, often right after a run
/// began. The run used to read and embed each of them to its end, only to find that it was no longer the
/// file it had listed, and logged a stack trace for each. The runtime and the chunker are missing here, so a run which
/// reads any of these files fails with another exception, which the log would show.
/// </remarks>
[TestFixture]
public sealed class FilesChangedSinceListingTests
{
    private const string DATA_SOURCE_ID = "5b2e8c1d-9f47-4a36-8d05-7c1e2f3a4b60";

    private const string EMBEDDING_ID = "2d4f6a8c-1b3e-4c5d-9e7f-0a1b2c3d4e50";

    private const string STORED_SOURCE_HASH = "STORED-SOURCE-HASH";

    private static readonly DateTime LISTED_WRITE_TIME = new(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);

    private static readonly DateTime LATER_WRITE_TIME = new(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);

    private string testRoot = string.Empty;

    private DataSourceEmbeddingManifest manifest = new();

    private LogRecorder log = new();

    private IEnumerable<LogEntry> Problems => this.log.Entries.Where(entry => entry.Level >= LogLevel.Warning);

    [SetUp]
    public void CreateTestRoot()
    {
        this.testRoot = Path.Combine(Path.GetTempPath(), $"ai-studio-changed-{Guid.NewGuid():N}");
        this.manifest = new() { SourceHash = STORED_SOURCE_HASH };
        this.log = new();
        Directory.CreateDirectory(this.testRoot);
    }

    [TearDown]
    public void DeleteTestRoot()
    {
        if (Directory.Exists(this.testRoot))
            Directory.Delete(this.testRoot, true);
    }

    [Test]
    public async Task AFileWhichChangedSinceTheListingIsNotRead()
    {
        var file = await this.CreateFileAsync("Größe 日本.md", "The first version.");
        var storedRecord = await this.StoreAsync(file, "An even older version.");

        var (outcome, statuses, pass) = await this.RunAsync(() => Change(file, "The version of another branch."));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(IndexedRunOutcome.DONE));
            Assert.That(this.Problems.Select(entry => entry.Exception), Is.All.Null, "Reading the file fails without a runtime, so an exception means that the run tried.");
            Assert.That(this.manifest.Files[file], Is.EqualTo(storedRecord), "A search finds the version the index holds until a run reads the new one.");
            Assert.That(statuses[^1].State, Is.EqualTo(DataSourceEmbeddingState.FAILED), "The index does not hold the file as it is now, and the page has to say so until the next run.");
            Assert.That(statuses[^1].Failures.Select(failure => failure.DocumentKey), Is.EquivalentTo([file]));
            Assert.That(statuses[^1].FailedDocuments, Is.EqualTo(1));
            Assert.That(pass.TryGetEarlierFailure(file, FileSourceIndexer.BuildFileMetadataHash(new FileInfo(file)), out _), Is.False, "The next step of the pass lists the file as it is now, and reads it.");
        }
    }

    [Test]
    public async Task ManyChangedFilesMakeOneWarningWithoutAStackTrace()
    {
        var files = new List<string>();
        for (var number = 1; number <= 5; number++)
            files.Add(await this.CreateFileAsync($"page-{number}.md", $"Page {number}."));

        var (_, statuses, _) = await this.RunAsync(() => files.ForEach(file => Change(file, "Changed meanwhile.")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(statuses[^1].FailedDocuments, Is.EqualTo(files.Count));
            Assert.That(this.Problems.Count(), Is.EqualTo(1), "A checkout changes hundreds of files at once, so they share one line.");
            Assert.That(this.Problems.Select(entry => entry.Exception), Is.All.Null, "Files change all the time, so a stack trace is nothing but noise.");
            Assert.That(this.Problems.First().Message, Does.Contain($"{files.Count} file(s)").And.Contain("page-1.md").And.Contain("page-3.md").And.Not.Contain("page-4.md"), "A few examples are enough.");
        }
    }

    [Test]
    public async Task AFileSavedAgainWithoutEditsKeepsItsChunks()
    {
        const string CONTENT = "The same text as before.";
        var file = await this.CreateFileAsync("notes.md", CONTENT);
        var storedRecord = await this.StoreAsync(file, CONTENT);

        var (_, statuses, _) = await this.RunAsync(() => Change(file, CONTENT));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(statuses[^1].State, Is.EqualTo(DataSourceEmbeddingState.COMPLETED), "The index holds the content of the file, whenever it was saved.");
            Assert.That(this.manifest.Files[file].ContentHash, Is.EqualTo(storedRecord.ContentHash));
            Assert.That(this.manifest.Files[file].ChunkCount, Is.EqualTo(storedRecord.ChunkCount));
            Assert.That(this.Problems, Is.Empty);
        }
    }

    [Test]
    public async Task AFileDeletedSinceTheListingIsNoFailure()
    {
        var file = await this.CreateFileAsync("draft.md", "A draft.");

        var (outcome, statuses, _) = await this.RunAsync(() => File.Delete(file));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(IndexedRunOutcome.MORE_TO_DO), "The next step lists the files anew, and finds a renamed file under its new name.");
            Assert.That(statuses[^1].FailedDocuments, Is.Zero);
            Assert.That(this.Problems, Is.Empty);
        }
    }

    [Test]
    public async Task ARunWithoutChangesSaysNothing()
    {
        var file = await this.CreateFileAsync("notes.md", "Some text.");
        await this.StoreAsync(file, "Some text.");

        var (_, statuses, _) = await this.RunAsync(() => { });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(statuses[^1].State, Is.EqualTo(DataSourceEmbeddingState.COMPLETED));
            Assert.That(this.Problems, Is.Empty);
        }
    }

    private async Task<string> CreateFileAsync(string name, string content)
    {
        var path = Path.Combine(this.testRoot, name);
        await File.WriteAllTextAsync(path, content);
        File.SetLastWriteTimeUtc(path, LISTED_WRITE_TIME);
        return path;
    }

    private static void Change(string path, string content)
    {
        File.WriteAllText(path, content);
        File.SetLastWriteTimeUtc(path, LATER_WRITE_TIME);
    }

    /// <summary>
    /// Puts a file into the index under a fingerprint of before, so the run wants to look at it.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="indexedContent">The content the index holds of it.</param>
    /// <returns>What the manifest knows about the file.</returns>
    private async Task<EmbeddedFileRecord> StoreAsync(string path, string indexedContent)
    {
        var indexedVersion = Path.Combine(this.testRoot, "indexed-version.tmp");
        await File.WriteAllTextAsync(indexedVersion, indexedContent);
        var contentHash = await FileContentHash.ComputeAsync(indexedVersion, CancellationToken.None);
        File.Delete(indexedVersion);

        var record = new EmbeddedFileRecord("FINGERPRINT", 1024, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, 4,
            RelativePath: Path.GetFileName(path), ParentFileId: IndexedDocumentIds.CreateParentId(DATA_SOURCE_ID, path), ContentHash: contentHash);
        this.manifest.Files[path] = record;
        return record;
    }

    /// <summary>
    /// Runs the indexer over the test folder.
    /// </summary>
    /// <param name="changeFiles">Called once the run listed the files and is about to read the first one.</param>
    private async Task<RunResult> RunAsync(Action changeFiles)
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
        var pass = new IndexingPass(new DataSourceRunSignature("TEST-EMBEDDING-SIGNATURE", string.Empty));
        var context = new IndexedRunContext(
            dataSource,
            embeddingProvider,
            embeddingProvider.CreateProvider(),
            new MemoryVectorStore(),
            new NoIndexStoreClient("Test index store", "Not available in tests."),
            this.manifest,
            new RunShare(RunShare.DEFAULT_DURATION),
            pass,
            new PromptInjectionGuardService(null!, settingsManager, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance).BeginAction(),
            settingsManager,
            PublishStatus,
            NullLogger.Instance);

        using var indexer = new FileSourceIndexer(settingsManager, null!, null!, null!, this.log);
        var outcome = await indexer.ProcessAsync(context, DataSourceEmbeddingRefreshMode.HASH_CHECK, CancellationToken.None);
        return new(outcome, statuses, pass);

        // The first status comes right after the files were listed and sorted, before any of them is read:
        void PublishStatus(DataSourceEmbeddingStatus status)
        {
            if (statuses.Count is 0)
                changeFiles();

            statuses.Add(status);
        }
    }

    private sealed record RunResult(IndexedRunOutcome Outcome, List<DataSourceEmbeddingStatus> Statuses, IndexingPass Pass);
}