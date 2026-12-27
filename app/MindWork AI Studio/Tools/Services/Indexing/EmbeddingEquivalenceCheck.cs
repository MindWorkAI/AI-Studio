using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Databases.VectorStore;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// Checks whether an embedding provider makes the vectors a data source has stored, so that its index can stay.
/// </summary>
/// <remarks>
/// The same model may move to another place: another server, a gateway in front of it, or another
/// entry for the same server. Each of them changes the embedding signature, which would otherwise
/// throw the whole index away and send every document to the embedding provider once more. This
/// check asks the new place for the vectors of some stored chunks and compares them with the stored
/// ones, cf. EmbeddingEquivalence.
///
/// It compares with the stored vectors, not with what the old place makes today. The old place may be
/// gone, or an organization changed its address and nobody knows it anymore. And it may have changed
/// since: a model updated under the same name makes other vectors than the stored ones.
///
/// The chunks keep their texts exactly as they went to the embedding provider, cf. ChunkTextHash.
/// These texts passed the prompt injection filter before they were stored, and they go to an
/// embedding model only. Whoever calls this makes sure that the embedding provider may read the data
/// source, cf. DataSourceEmbeddingService.AllowsEmbedding.
/// </remarks>
internal static class EmbeddingEquivalenceCheck
{
    /// <summary>
    /// How many of the longest chunks are compared, since a provider which cuts a text short shows on them.
    /// </summary>
    public const int LONGEST_CHUNKS = 4;

    /// <summary>
    /// How many further chunks are compared, spread over the documents.
    /// </summary>
    public const int SPREAD_CHUNKS = 20;

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(EmbeddingEquivalenceCheck).Namespace, nameof(EmbeddingEquivalenceCheck));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(EmbeddingEquivalenceCheck).Namespace, nameof(EmbeddingEquivalenceCheck));

    /// <summary>
    /// Whether the stored index of a data source might stay with the current embedding settings, once its vectors pass the check.
    /// </summary>
    /// <remarks>
    /// Only where the model runs may differ, cf. DataSourceEmbeddingService.BuildChunkingSignature:
    /// then the stored chunks are exactly the texts the current embedding provider would get. An
    /// index whose chunks were cut differently, or whose chunking is unknown because no run wrote it
    /// yet, is built anew.
    /// </remarks>
    /// <param name="storedEmbeddingSignature">The embedding signature of the stored index.</param>
    /// <param name="storedChunkingSignature">The chunking signature of the stored index, or null when unknown.</param>
    /// <param name="storedVectorSize">The size of the stored vectors, 0 when nothing is stored.</param>
    /// <param name="currentEmbeddingSignature">The embedding signature the current settings make.</param>
    /// <param name="currentChunkingSignature">The chunking signature the current settings make.</param>
    /// <returns>True when the check decides whether the index stays.</returns>
    public static bool IsCandidate(string storedEmbeddingSignature, string? storedChunkingSignature, int storedVectorSize, string currentEmbeddingSignature, string currentChunkingSignature) =>
        storedVectorSize > 0
        && storedChunkingSignature is not null
        && !string.IsNullOrEmpty(storedEmbeddingSignature)
        && !string.Equals(storedEmbeddingSignature, currentEmbeddingSignature, StringComparison.Ordinal)
        && string.Equals(storedChunkingSignature, currentChunkingSignature, StringComparison.Ordinal);

    /// <summary>
    /// Whether the stored index of a data source might stay with the current embedding settings, once its vectors pass the check.
    /// </summary>
    /// <param name="storedState">What the index holds about the data source, or null when it holds nothing.</param>
    /// <param name="currentEmbeddingSignature">The embedding signature the current settings make.</param>
    /// <param name="currentChunkingSignature">The chunking signature the current settings make.</param>
    /// <returns>True when the check decides whether the index stays.</returns>
    public static bool IsCandidate(DataSourceIndexState? storedState, string currentEmbeddingSignature, string currentChunkingSignature) =>
        storedState is not null && IsCandidate(storedState.EmbeddingSignature, storedState.ChunkingSignature, storedState.VectorSize, currentEmbeddingSignature, currentChunkingSignature);

    /// <summary>
    /// Decides what a run does with the stored index of a data source.
    /// </summary>
    /// <remarks>
    /// Only a check which found the same vectors keeps an index whose embedding signature changed. One
    /// which could not ask the embedding provider settles nothing, so the index stays until a later run
    /// knows: building it anew because a server was down for a moment would cost the same as never
    /// checking at all.
    /// </remarks>
    /// <param name="storedEmbeddingSignature">The embedding signature of the stored index.</param>
    /// <param name="currentEmbeddingSignature">The embedding signature the current settings make.</param>
    /// <param name="verdict">The verdict of the check, or null when the index was no candidate for it, cf. IsCandidate.</param>
    /// <returns>What the run does with the stored index.</returns>
    public static StoredIndexDecision Decide(string storedEmbeddingSignature, string currentEmbeddingSignature, EmbeddingEquivalenceVerdict? verdict)
    {
        if (string.Equals(storedEmbeddingSignature, currentEmbeddingSignature, StringComparison.Ordinal))
            return StoredIndexDecision.KEEP;

        return verdict switch
        {
            null => StoredIndexDecision.RESET,
            EmbeddingEquivalenceVerdict.EQUIVALENT => StoredIndexDecision.ADOPT,
            EmbeddingEquivalenceVerdict.DIFFERENT => StoredIndexDecision.RESET,
            _ => StoredIndexDecision.HOLD
        };
    }

    /// <summary>
    /// Compares some stored vectors of a data source with the ones an embedding provider makes of the same texts now.
    /// </summary>
    /// <remarks>
    /// Asks the embedding provider batch by batch and stops at the first batch which settles that the
    /// vectors differ, so another model costs a single request. A failure of the stores is no answer
    /// about the embedding provider and goes to the caller.
    /// </remarks>
    /// <param name="dataSource">The data source whose index is compared.</param>
    /// <param name="embeddingProvider">The embedding provider to ask.</param>
    /// <param name="provider">The provider which reaches it.</param>
    /// <param name="indexStore">The index store, which holds the chunk texts.</param>
    /// <param name="vectorStore">The vector store, which holds the stored vectors.</param>
    /// <param name="settingsManager">The settings, which the provider needs for its requests.</param>
    /// <param name="apiKeyProvisional">The API key the user is entering, or null for the stored one.</param>
    /// <param name="logger">The log, which gets one line about the outcome.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The verdict, with how alike the vectors are.</returns>
    public static async Task<EmbeddingEquivalenceResult> RunAsync(IDataSourceBase dataSource, EmbeddingProvider embeddingProvider, IProvider provider, IndexStoreClient indexStore, VectorStoreClient vectorStore, SettingsManager settingsManager, string? apiKeyProvisional, ILogger logger, CancellationToken token)
    {
        var result = await CompareAsync(dataSource, embeddingProvider, provider, indexStore, vectorStore, settingsManager, apiKeyProvisional, token);
        logger.LogInformation(
            "Compared {ComparedChunks} stored chunks of data source '{DataSourceName}' ({DataSourceId}) with the vectors of embedding provider '{EmbeddingProviderId}' (model '{EmbeddingModelId}'): {Verdict}. MinimumSimilarity={MinimumSimilarity}, MedianSimilarity={MedianSimilarity}, RequiredSimilarity={RequiredSimilarity}, Failure='{Failure}'.",
            result.ComparedChunks,
            dataSource.Name,
            dataSource.Id,
            embeddingProvider.Id,
            embeddingProvider.Model.Id,
            result.Verdict,
            result.MinimumSimilarity,
            result.MedianSimilarity,
            EmbeddingEquivalence.MIN_COSINE_SIMILARITY,
            result.Failure?.Message ?? string.Empty);

        return result;
    }

    private static async Task<EmbeddingEquivalenceResult> CompareAsync(IDataSourceBase dataSource, EmbeddingProvider embeddingProvider, IProvider provider, IndexStoreClient indexStore, VectorStoreClient vectorStore, SettingsManager settingsManager, string? apiKeyProvisional, CancellationToken token)
    {
        var probeChunks = await indexStore.GetProbeChunksAsync(dataSource.Id, LONGEST_CHUNKS, SPREAD_CHUNKS, token);
        if (probeChunks.Count == 0)
            return EmbeddingEquivalenceResult.NOTHING_TO_COMPARE;

        var collectionName = DataSourceEmbeddingNames.GetCollectionName(dataSource.Id);
        var storedVectors = (await vectorStore.RetrieveVectorsAsync(collectionName, probeChunks.Select(chunk => chunk.ChunkId).ToList(), token))
            .ToDictionary(storedVector => storedVector.PointId, storedVector => storedVector.Vector, StringComparer.OrdinalIgnoreCase);

        // A chunk whose point is missing has nothing to compare with:
        var comparableChunks = probeChunks.Where(chunk => storedVectors.ContainsKey(chunk.ChunkId)).ToList();
        if (comparableChunks.Count == 0)
            return EmbeddingEquivalenceResult.NOTHING_TO_COMPARE;

        var comparedStoredVectors = new List<IReadOnlyList<float>>(comparableChunks.Count);
        var comparedCurrentVectors = new List<IReadOnlyList<float>>(comparableChunks.Count);
        var result = EmbeddingEquivalenceResult.NOTHING_TO_COMPARE;
        foreach (var batch in comparableChunks.Chunk(embeddingProvider.EffectiveEmbeddingBatchSize))
        {
            var texts = batch.Select(chunk => chunk.Text).ToList();
            IReadOnlyList<IReadOnlyList<float>> currentVectors;
            try
            {
                currentVectors = await provider.EmbedTextAsync(embeddingProvider.Model, settingsManager, apiKeyProvisional, token, texts);
                token.ThrowIfCancellationRequested();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                return EmbeddingEquivalenceResult.Unavailable(exception);
            }

            if (currentVectors.Count != texts.Count)
                return EmbeddingEquivalenceResult.Unavailable(new InvalidOperationException(string.Format(TB("The embedding provider answered with {0} vectors for {1} texts."), currentVectors.Count, texts.Count)));

            if (currentVectors.Any(vector => vector.Count == 0 || vector.Any(value => !float.IsFinite(value))))
                return EmbeddingEquivalenceResult.Unavailable(new InvalidOperationException(TA("The embedding provider answered with an empty vector or an invalid number. Please select another embedding model or provider.")));

            comparedStoredVectors.AddRange(batch.Select(chunk => storedVectors[chunk.ChunkId]));
            comparedCurrentVectors.AddRange(currentVectors);
            result = EmbeddingEquivalence.Judge(comparedStoredVectors, comparedCurrentVectors);
            if (result.Verdict is not EmbeddingEquivalenceVerdict.EQUIVALENT)
                return result;
        }

        return result;
    }
}