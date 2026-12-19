namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// Whether an embedding provider makes the vectors a data source has stored.
/// </summary>
/// <remarks>
/// UNAVAILABLE comes first, so a value nobody set keeps the index and names no reason to drop it.
/// </remarks>
public enum EmbeddingEquivalenceVerdict
{
    /// <summary>
    /// The embedding provider could not be asked, or answered with something unusable. The index stays
    /// until a later check can tell.
    /// </summary>
    UNAVAILABLE,

    /// <summary>
    /// The embedding provider makes other vectors, or there was nothing to compare. The index has to be
    /// built anew.
    /// </summary>
    DIFFERENT,

    /// <summary>
    /// The embedding provider makes the stored vectors, so the index stays as it is.
    /// </summary>
    EQUIVALENT,
}