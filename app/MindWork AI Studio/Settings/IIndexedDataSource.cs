using AIStudio.Provider;

namespace AIStudio.Settings;

/// <summary>
/// A data source whose content AI Studio embeds and indexes itself.
/// </summary>
/// <remarks>
/// The embedding signature, the chunking and the embedding provider are worked out from these
/// members alone. That is why the indexer serves every data source implementing this interface,
/// whether it is stored in DataSources or not.
/// </remarks>
public interface IIndexedDataSource : IDataSourceBase
{
    /// <summary>
    /// Which provider confidence level is required by this data source?
    /// </summary>
    public ConfidenceLevel ConfidenceLevel { get; set; }

    /// <summary>
    /// The unique identifier of the embedding provider used by this data source.
    /// </summary>
    public string EmbeddingId { get; set; }

    /// <summary>
    /// Optional maximum number of tokens per embedding chunk for this data source.
    /// A value of 0 means the embedding provider's setting is used.
    /// </summary>
    public int MaxChunkTokenLength { get; set; }

    /// <summary>
    /// Optional number of tokens to overlap between consecutive chunks.
    /// </summary>
    public int ChunkOverlapTokenLength { get; set; }

    /// <summary>
    /// Since when the user paused the updates of this data source, or null while they run.
    /// </summary>
    /// <remarks>
    /// While the updates are paused, AI Studio neither watches nor syncs the data source, and it
    /// starts no run for it. Its index stays as it is and can still be searched, even though it may
    /// be outdated. The value is part of neither signature: pausing and resuming change nothing the
    /// vectors or the selection of documents depend on.
    /// </remarks>
    public DateTimeOffset? UpdatesPausedSinceUtc { get; set; }
}