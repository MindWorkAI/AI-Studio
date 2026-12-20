using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tools.Services;

/// <remarks>
/// A dialog which is about to change the embedding provider of data sources asks here first whether
/// the new one computes the vectors they have stored, cf. EmbeddingEquivalenceCheck. Then it names
/// only the data sources whose prepared documents are really lost. The dialog decides nothing: only
/// the next run keeps or discards an index, cf. EnsureCompatibleManifestAsync, and it checks again.
/// </remarks>
public sealed partial class DataSourceEmbeddingService
{
    /// <summary>
    /// How long a dialog waits for the comparison of one data source.
    /// </summary>
    /// <remarks>
    /// Long enough for a local server which loads its model with the first request, short enough
    /// that a server which does not answer does not keep the user waiting. A data source which takes
    /// longer counts as not compared, and the next run compares it again.
    /// </remarks>
    private static readonly TimeSpan EMBEDDING_COMPARISON_TIMEOUT = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Picks the data sources whose stored index an embedding provider might keep, so that a dialog compares them.
    /// </summary>
    /// <remarks>
    /// Only a data source whose stored index was cut the way the embedding provider would cut it, and
    /// which may go to that provider at all: it has to be allowed for the data source and by the
    /// organization, since the comparison sends chunk texts to it. Everything else is asked about as
    /// before. Unclear counts as not comparable, which asks as before as well.
    /// </remarks>
    /// <param name="dataSources">The data sources as they would be stored, with a stored index whose embedding signature changes.</param>
    /// <param name="embeddingProvider">The embedding provider they would use.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The data sources to compare.</returns>
    public async Task<IReadOnlyList<IIndexedDataSource>> GetComparableDataSourcesAsync(IReadOnlyCollection<IDataSourceBase> dataSources, EmbeddingProvider embeddingProvider, CancellationToken token = default)
    {
        if (embeddingProvider == EmbeddingProvider.NONE || settingsManager.IsProviderProhibited(embeddingProvider.UsedLLMProvider))
            return [];

        var candidates = dataSources
            .Where(this.IsSupportedIndexedSource)
            .OfType<IIndexedDataSource>()
            .Where(dataSource => AllowsEmbedding(dataSource, embeddingProvider.GetConfidenceLevel(settingsManager)))
            .ToList();

        if (candidates.Count == 0)
            return [];

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(REINDEX_CHECK_TIMEOUT);

            var indexStore = await databaseClientProvider.GetIndexStoreAsync(timeout.Token);
            if (!indexStore.IsAvailable)
                return [];

            var comparable = new List<IIndexedDataSource>(candidates.Count);
            foreach (var dataSource in candidates)
            {
                var indexState = await indexStore.GetDataSourceStateAsync(dataSource.Id, timeout.Token);
                if (EmbeddingEquivalenceCheck.IsCandidate(indexState, BuildEmbeddingSignature(dataSource, embeddingProvider), BuildChunkingSignature(dataSource, embeddingProvider)))
                    comparable.Add(dataSource);
            }

            return comparable;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not tell which of {DataSourceCount} data source(s) might keep their stored index with embedding provider '{EmbeddingProviderId}'. Asking about all of them as before.", candidates.Count, embeddingProvider.Id);
            return [];
        }
    }

    /// <summary>
    /// Compares the stored index of a data source with the vectors an embedding provider makes, for a dialog.
    /// </summary>
    /// <remarks>
    /// Whatever keeps the comparison from an answer -- the provider, the stores, or the time it takes --
    /// counts as UNAVAILABLE, which tells the user that the next run compares again. Only the caller
    /// stopping it ends it with an exception.
    /// </remarks>
    /// <param name="dataSource">The data source as it would be stored, cf. GetComparableDataSourcesAsync.</param>
    /// <param name="embeddingProvider">The embedding provider it would use.</param>
    /// <param name="apiKeyProvisional">The API key the user is entering, or null for the stored one.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The verdict.</returns>
    public async Task<EmbeddingEquivalenceVerdict> CompareWithStoredIndexAsync(IIndexedDataSource dataSource, EmbeddingProvider embeddingProvider, string? apiKeyProvisional, CancellationToken token = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(EMBEDDING_COMPARISON_TIMEOUT);

        try
        {
            var indexStore = await databaseClientProvider.GetIndexStoreAsync(timeout.Token);
            var vectorStore = await databaseClientProvider.GetVectorStoreAsync(timeout.Token);
            if (!indexStore.IsAvailable || !vectorStore.IsAvailable)
                return EmbeddingEquivalenceVerdict.UNAVAILABLE;

            var result = await EmbeddingEquivalenceCheck.RunAsync(dataSource, embeddingProvider, embeddingProvider.CreateProvider(), indexStore, vectorStore, settingsManager, apiKeyProvisional, logger, timeout.Token);
            return result.Verdict;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not compare the stored index of data source '{DataSourceName}' ({DataSourceId}) with embedding provider '{EmbeddingProviderId}'.", dataSource.Name, dataSource.Id, embeddingProvider.Id);
            return EmbeddingEquivalenceVerdict.UNAVAILABLE;
        }
    }
}