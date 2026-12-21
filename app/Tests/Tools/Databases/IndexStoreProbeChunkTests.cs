using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tests.Tools.Databases;

/// <summary>
/// Checks which stored chunks are compared when a data source points at an embedding provider elsewhere.
/// </summary>
/// <remarks>
/// Only chunks a search finds have vectors which are known to be complete. The longest have to be
/// among them, since a provider which cuts long texts short shows on them alone. And the same chunks
/// have to come back every time, so that the check in a dialog and the one in the next run compare
/// the same texts.
/// </remarks>
[TestFixture]
public sealed class IndexStoreProbeChunkTests
{
    private const string DATA_SOURCE_ID = "6f1d6a4e-6a5e-4c62-9a4f-0f2d2c8b7a11";
    private const string OTHER_DATA_SOURCE_ID = "0c3f9b52-7d4e-4a1b-9e6f-2b8c5d7a1e40";

    private static readonly CancellationToken TOKEN = CancellationToken.None;

    [Test]
    public async Task OnlyChunksASearchFindsAreCompared()
    {
        await using var store = await TemporaryIndexStore.CreateAsync();
        await store.Client.UpsertDataSourceAsync(DATA_SOURCE_ID, "LOCAL_DIRECTORY", "b0a4c4d2-1f3e-4f0a-8c9d-5a6b7c8d9e01", "signature", "source-hash", 4, TOKEN);
        await store.Client.UpsertDataSourceAsync(OTHER_DATA_SOURCE_ID, "LOCAL_DIRECTORY", "b0a4c4d2-1f3e-4f0a-8c9d-5a6b7c8d9e01", "signature", "source-hash", 4, TOKEN);

        // Read again: its row names generation 1, while generation 0 still waits for its removal.
        await StoreDocumentAsync(store, DATA_SOURCE_ID, "/tmp/test-data/handbook.md", 1, ["The stored version.", "The current version."], [0, 1]);

        // Its first attempt broke off, so its row names no chunk yet.
        await StoreDocumentAsync(store, DATA_SOURCE_ID, "/tmp/test-data/draft.md", 0, ["An attempt which broke off."], [0], chunkCount: 0);

        await StoreDocumentAsync(store, OTHER_DATA_SOURCE_ID, "/tmp/other/notes.md", 0, ["A chunk of another data source."], [0]);

        var probeChunks = await store.Client.GetProbeChunksAsync(DATA_SOURCE_ID, EmbeddingEquivalenceCheck.LONGEST_CHUNKS, EmbeddingEquivalenceCheck.SPREAD_CHUNKS, TOKEN);

        Assert.That(probeChunks.Select(chunk => chunk.Text), Is.EqualTo(new[] { "The current version." }), "A stored generation the row no longer names, an attempt which broke off, and the chunks of another data source were never searched with this index.");
    }

    [Test]
    public async Task TheLongestComeFirstAndTheSameChunksComeBack()
    {
        await using var store = await TemporaryIndexStore.CreateAsync();
        await store.Client.UpsertDataSourceAsync(DATA_SOURCE_ID, "LOCAL_DIRECTORY", "b0a4c4d2-1f3e-4f0a-8c9d-5a6b7c8d9e01", "signature", "source-hash", 4, TOKEN);

        var texts = Enumerable.Range(0, 40).Select(number => new string('a', 10 + number)).ToList();
        await StoreDocumentAsync(store, DATA_SOURCE_ID, "/tmp/test-data/handbook.md", 0, texts, Enumerable.Repeat(0, texts.Count).ToList());

        var probeChunks = await store.Client.GetProbeChunksAsync(DATA_SOURCE_ID, 4, 20, TOKEN);
        var probeChunksAgain = await store.Client.GetProbeChunksAsync(DATA_SOURCE_ID, 4, 20, TOKEN);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(probeChunks, Has.Count.EqualTo(24));
            Assert.That(probeChunks.Take(4).Select(chunk => chunk.Text.Length), Is.EqualTo(new[] { 49, 48, 47, 46 }), "A provider which cuts long texts short shows on the longest chunks alone.");
            Assert.That(probeChunks.Select(chunk => chunk.ChunkId), Is.Unique, "No chunk is compared twice.");
            Assert.That(probeChunksAgain, Is.EqualTo(probeChunks), "The check in a dialog and the one in the next run compare the same texts.");
        }
    }

    private static async Task StoreDocumentAsync(TemporaryIndexStore store, string dataSourceId, string path, int fileGeneration, IReadOnlyList<string> chunkTexts, IReadOnlyList<int> chunkGenerations, int? chunkCount = null)
    {
        var now = DateTimeOffset.UtcNow;
        var parentFileId = IndexedDocumentIds.CreateParentId(dataSourceId, path);
        await store.Client.UpsertFileAsync(dataSourceId, new EmbeddingStateFile(parentFileId, path, Path.GetFileName(path), Path.GetFileName(path), "md", "fingerprint", 64, now, now, now, chunkCount ?? chunkTexts.Count, Generation: fileGeneration), TOKEN);
        await store.Client.UpsertChunksAsync(
            dataSourceId,
            chunkTexts.Select((text, position) => new EmbeddingStateChunk(IndexedDocumentIds.CreateChunkId(dataSourceId, $"{path}|{chunkGenerations[position]}", position), parentFileId, null, null, position, text, now, ChunkTextHash.Of(text), chunkGenerations[position])).ToList(),
            TOKEN);
    }
}