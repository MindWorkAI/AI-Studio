namespace AIStudio.Tools.Databases.IndexStore;

internal sealed class EmbeddingStateDataSourceEntity
{
    public string DataSourceId { get; set; } = string.Empty;

    public string DataSourceType { get; set; } = string.Empty;

    public string EmbeddingProviderId { get; set; } = string.Empty;

    public string EmbeddingSignature { get; set; } = string.Empty;

    /// <summary>
    /// How the stored chunks were cut, cf. DataSourceEmbeddingService.BuildChunkingSignature, or null when unknown.
    /// </summary>
    /// <remarks>
    /// Unknown for a data source indexed before v26.12.2 until its next run, which writes it as long as
    /// the embedding signature still matches.
    /// </remarks>
    public string? ChunkingSignature { get; set; }

    public string SourceHash { get; set; } = string.Empty;

    public int VectorSize { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }

    public List<EmbeddingStateFileEntity> Files { get; set; } = [];

    public List<IndexingFailureEntity> PermanentIndexingFailures { get; set; } = [];
}
