using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools.Databases;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Databases.VectorStore;
using AIStudio.Tools.Services.Indexing;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks whether an index stays when its data source points at an embedding provider elsewhere.
/// </summary>
/// <remarks>
/// The check asks the new embedding provider for the vectors of some stored chunks and compares them
/// with the stored ones. It has to keep an index only for vectors which really are alike, ask as
/// little as possible when they are not, and tell a provider it cannot reach apart from one which
/// answers differently: the first keeps the index for a later check, the second rebuilds it.
/// </remarks>
[TestFixture]
public sealed class EmbeddingEquivalenceCheckTests
{
    private const string DATA_SOURCE_ID = "6f1d6a4e-6a5e-4c62-9a4f-0f2d2c8b7a11";
    private const string EMBEDDING_ID = "b0a4c4d2-1f3e-4f0a-8c9d-5a6b7c8d9e01";
    private const string PATH = "/tmp/test-data/handbook.md";
    private const string CURRENT_SIGNATURE = "2|e3b8d6a2-4c1f-4b7e-9a0d-8f2c6e1b5a39|SELF_HOSTED|embedding-small|VLLM|http://localhost:4000|NONE||8192|512|100";
    private const string STORED_SIGNATURE = "2|b0a4c4d2-1f3e-4f0a-8c9d-5a6b7c8d9e01|OPEN_AI|text-embedding-3-small|NONE|http://localhost:1234|NONE||8192|512|100";
    private const string CHUNKING_SIGNATURE = "2||8192|512|100";

    private static readonly CancellationToken TOKEN = CancellationToken.None;

    private static readonly DataSourceLocalDirectory DATA_SOURCE = new()
    {
        Num = 1,
        Id = DATA_SOURCE_ID,
        Name = "Test data",
        Type = DataSourceType.LOCAL_DIRECTORY,
        EmbeddingId = EMBEDDING_ID,
        Path = "/tmp/test-data",
    };

    [Test]
    public async Task AProviderWhichMakesTheStoredVectorsKeepsTheIndex()
    {
        await using var index = await StoredIndex.CreateAsync("Pricing", "Delivery times", "Warranty");
        var provider = new ProbeProvider(text => VectorOf(text).Select(value => value + 0.001f).ToList());

        var result = await index.CheckAsync(provider);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Verdict, Is.EqualTo(EmbeddingEquivalenceVerdict.EQUIVALENT));
            Assert.That(result.ComparedChunks, Is.EqualTo(3));
            Assert.That(provider.EmbeddedTexts, Is.EquivalentTo(new[] { "Pricing", "Delivery times", "Warranty" }), "Exactly the stored texts go to the provider, nothing else.");
            Assert.That(provider.APIKeys, Is.All.Null, "A run uses the stored key.");
        }
    }

    [Test]
    public async Task TheKeyBeingEnteredGoesWithEveryRequest()
    {
        await using var index = await StoredIndex.CreateAsync("Pricing", "Delivery times", "Warranty");
        var provider = new ProbeProvider(text => VectorOf(text).ToList());

        await index.CheckAsync(provider, embeddingBatchSize: 1, apiKeyProvisional: "sk-test-entered");

        Assert.That(provider.APIKeys, Is.EqualTo(new[] { "sk-test-entered", "sk-test-entered", "sk-test-entered" }), "A dialog checks the provider with the key the user typed and did not save yet.");
    }

    [Test]
    public async Task AnotherModelIsFoundWithTheFirstRequest()
    {
        var texts = Enumerable.Range(0, 30).Select(number => $"Section {number:D2}").ToArray();
        await using var index = await StoredIndex.CreateAsync(texts);
        var provider = new ProbeProvider(text => VectorOf(text).Select(value => -value).ToList());

        var result = await index.CheckAsync(provider, embeddingBatchSize: 8);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Verdict, Is.EqualTo(EmbeddingEquivalenceVerdict.DIFFERENT));
            Assert.That(provider.Requests, Is.EqualTo(1), "Another model shows with the first batch, so it costs a single request.");
        }
    }

    [Test]
    public async Task AProviderWhichCannotBeReachedLeavesTheIndexForALaterCheck()
    {
        await using var index = await StoredIndex.CreateAsync("Pricing", "Delivery times");
        var provider = new ProbeProvider(_ => throw new HttpRequestException("The embedding provider is not reachable."));

        var result = await index.CheckAsync(provider);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Verdict, Is.EqualTo(EmbeddingEquivalenceVerdict.UNAVAILABLE), "A provider which cannot be reached says nothing about its vectors.");
            Assert.That(result.Failure, Is.TypeOf<HttpRequestException>());
        }
    }

    [Test]
    public async Task AnUnusableAnswerLeavesTheIndexForALaterCheck()
    {
        await using var index = await StoredIndex.CreateAsync("Pricing", "Delivery times");
        var provider = new ProbeProvider(_ => []);

        var result = await index.CheckAsync(provider);

        Assert.That(result.Verdict, Is.EqualTo(EmbeddingEquivalenceVerdict.UNAVAILABLE), "An empty vector is a failure of the provider, which a rebuild would run into just the same.");
    }

    [Test]
    public async Task AChunkWithoutAStoredVectorIsLeftOut()
    {
        await using var index = await StoredIndex.CreateAsync("Pricing", "Delivery times", "Warranty");
        index.Vectors.Points.Remove(StoredIndex.ChunkIdOf(1));
        var provider = new ProbeProvider(text => VectorOf(text).ToList());

        var result = await index.CheckAsync(provider);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Verdict, Is.EqualTo(EmbeddingEquivalenceVerdict.EQUIVALENT));
            Assert.That(result.ComparedChunks, Is.EqualTo(2));
            Assert.That(provider.EmbeddedTexts, Does.Not.Contain("Delivery times"), "A text without a stored vector has nothing to be compared with.");
        }
    }

    [Test]
    public async Task ADataSourceWithoutChunksHasNothingToCompare()
    {
        await using var index = await StoredIndex.CreateAsync();
        var provider = new ProbeProvider(text => VectorOf(text).ToList());

        var result = await index.CheckAsync(provider);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(EmbeddingEquivalenceResult.NOTHING_TO_COMPARE));
            Assert.That(provider.Requests, Is.Zero);
        }
    }

    [Test]
    public void OnlyAnIndexWhichWasCutTheSameWayIsChecked()
    {
        var stored = new DataSourceIndexState(EMBEDDING_ID, STORED_SIGNATURE, "source-hash", 4, CHUNKING_SIGNATURE);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(EmbeddingEquivalenceCheck.IsCandidate(stored, CURRENT_SIGNATURE, CHUNKING_SIGNATURE), Is.True, "Only where the model runs changed, so the stored chunks are the texts the new provider would get.");
            Assert.That(EmbeddingEquivalenceCheck.IsCandidate(stored, CURRENT_SIGNATURE, "2||8192|1024|100"), Is.False, "Chunks cut differently are no texts the new provider would get.");
            Assert.That(EmbeddingEquivalenceCheck.IsCandidate(stored with { ChunkingSignature = null }, CURRENT_SIGNATURE, CHUNKING_SIGNATURE), Is.False, "No run wrote how the chunks were cut, so nobody knows.");
            Assert.That(EmbeddingEquivalenceCheck.IsCandidate(stored with { VectorSize = 0 }, CURRENT_SIGNATURE, CHUNKING_SIGNATURE), Is.False, "No vector is stored, so nothing would be kept.");
            Assert.That(EmbeddingEquivalenceCheck.IsCandidate(stored, STORED_SIGNATURE, CHUNKING_SIGNATURE), Is.False, "Nothing changed, so nothing needs checking.");
            Assert.That(EmbeddingEquivalenceCheck.IsCandidate(null, CURRENT_SIGNATURE, CHUNKING_SIGNATURE), Is.False, "Nothing is stored at all.");
        }
    }

    [Test]
    public void OnlyTheSameVectorsKeepAnIndexWithAnotherSignature()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(EmbeddingEquivalenceCheck.Decide(STORED_SIGNATURE, CURRENT_SIGNATURE, EmbeddingEquivalenceVerdict.EQUIVALENT), Is.EqualTo(StoredIndexDecision.ADOPT), "The new provider computes the stored vectors, so every document stays.");
            Assert.That(EmbeddingEquivalenceCheck.Decide(STORED_SIGNATURE, CURRENT_SIGNATURE, EmbeddingEquivalenceVerdict.DIFFERENT), Is.EqualTo(StoredIndexDecision.RESET), "Other vectors cannot be searched with the new provider.");
            Assert.That(EmbeddingEquivalenceCheck.Decide(STORED_SIGNATURE, CURRENT_SIGNATURE, null), Is.EqualTo(StoredIndexDecision.RESET), "An index which was no candidate for the check is built anew, as always.");
            Assert.That(EmbeddingEquivalenceCheck.Decide(STORED_SIGNATURE, STORED_SIGNATURE, null), Is.EqualTo(StoredIndexDecision.KEEP), "Nothing changed.");
            Assert.That(EmbeddingEquivalenceCheck.Decide(STORED_SIGNATURE, STORED_SIGNATURE, EmbeddingEquivalenceVerdict.DIFFERENT), Is.EqualTo(StoredIndexDecision.KEEP), "With the same signature, no verdict counts.");
        }
    }

    [Test]
    public void AProviderWhichCannotBeAskedKeepsTheIndexForALaterCheck()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(EmbeddingEquivalenceCheck.Decide(STORED_SIGNATURE, CURRENT_SIGNATURE, EmbeddingEquivalenceVerdict.UNAVAILABLE), Is.EqualTo(StoredIndexDecision.HOLD), "A server which is down for a moment must not cost the whole index.");
            Assert.That(EmbeddingEquivalenceCheck.Decide(STORED_SIGNATURE, CURRENT_SIGNATURE, default(EmbeddingEquivalenceVerdict)), Is.EqualTo(StoredIndexDecision.HOLD), "A verdict nobody set throws nothing away.");
            Assert.That(default(StoredIndexDecision), Is.EqualTo(StoredIndexDecision.HOLD), "A decision nobody made throws nothing away.");
        }
    }

    /// <summary>
    /// A vector made from a text, with positive values only, so that negating it gives one pointing the opposite way.
    /// </summary>
    private static float[] VectorOf(string text) => Convert.FromHexString(ChunkTextHash.Of(text)[..8]).Select(value => value + 1f).ToArray();

    /// <summary>
    /// A data source with one document whose chunks are stored in both stores.
    /// </summary>
    private sealed class StoredIndex(TemporaryIndexStore store) : IAsyncDisposable
    {
        public MemoryVectorStore Vectors { get; } = new();

        public static string ChunkIdOf(int position) => IndexedDocumentIds.CreateChunkId(DATA_SOURCE_ID, "fingerprint", position);

        /// <param name="chunkTexts">The texts of the chunks of the document, none for a data source without a document.</param>
        public static async Task<StoredIndex> CreateAsync(params string[] chunkTexts)
        {
            var store = await TemporaryIndexStore.CreateAsync();
            var index = new StoredIndex(store);
            await store.Client.UpsertDataSourceAsync(DATA_SOURCE_ID, "LOCAL_DIRECTORY", EMBEDDING_ID, STORED_SIGNATURE, "source-hash", 4, TOKEN);
            if (chunkTexts.Length == 0)
                return index;

            var now = DateTimeOffset.UtcNow;
            var parentFileId = IndexedDocumentIds.CreateParentId(DATA_SOURCE_ID, PATH);
            await store.Client.UpsertFileAsync(DATA_SOURCE_ID, new EmbeddingStateFile(parentFileId, PATH, "handbook.md", "handbook.md", "md", "fingerprint", 64, now, now, now, chunkTexts.Length), TOKEN);
            await store.Client.UpsertChunksAsync(DATA_SOURCE_ID, chunkTexts.Select((text, position) => new EmbeddingStateChunk(ChunkIdOf(position), parentFileId, null, null, position, text, now, ChunkTextHash.Of(text))).ToList(), TOKEN);

            for (var position = 0; position < chunkTexts.Length; position++)
            {
                var chunkId = ChunkIdOf(position);
                index.Vectors.Points[chunkId] = new VectorStoragePoint(chunkId, VectorOf(chunkTexts[position]), DATA_SOURCE_ID, "LOCAL_DIRECTORY", chunkId, parentFileId, PATH, PATH, "handbook.md", "handbook.md", "md", null, null, position, chunkTexts[position], "fingerprint", now, now, now, 0);
            }

            return index;
        }

        public Task<EmbeddingEquivalenceResult> CheckAsync(ProbeProvider provider, int embeddingBatchSize = 0, string? apiKeyProvisional = null)
        {
            var embeddingProvider = new EmbeddingProvider(2, "e3b8d6a2-4c1f-4b7e-9a0d-8f2c6e1b5a39", "Gateway", LLMProviders.SELF_HOSTED, new("embedding-small", "embedding-small")) with { EmbeddingBatchSize = embeddingBatchSize };
            var settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);
            return EmbeddingEquivalenceCheck.RunAsync(DATA_SOURCE, embeddingProvider, provider, store.Client, this.Vectors, settingsManager, apiKeyProvisional, NullLogger.Instance, TOKEN);
        }

        public ValueTask DisposeAsync() => store.DisposeAsync();
    }

    /// <summary>
    /// An embedding provider which answers every text with a vector made by a function, and notes what it was asked.
    /// </summary>
    private sealed class ProbeProvider(Func<string, IReadOnlyList<float>> vectorOf) : NoProvider, IProvider
    {
        public List<string> EmbeddedTexts { get; } = [];

        public int Requests { get; private set; }

        public List<string?> APIKeys { get; } = [];

        Task<IReadOnlyList<IReadOnlyList<float>>> IProvider.EmbedTextAsync(Model embeddingModel, SettingsManager settingsManager, string? apiKeyProvisional, CancellationToken token, params List<string> texts)
        {
            this.Requests++;
            this.APIKeys.Add(apiKeyProvisional);
            this.EmbeddedTexts.AddRange(texts);
            return Task.FromResult<IReadOnlyList<IReadOnlyList<float>>>(texts.Select(vectorOf).ToList());
        }
    }
}