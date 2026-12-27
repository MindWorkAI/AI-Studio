namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// What comparing stored vectors with the ones an embedding provider makes now came to.
/// </summary>
/// <param name="Verdict">Whether the embedding provider makes the stored vectors.</param>
/// <param name="ComparedChunks">How many chunks were compared.</param>
/// <param name="MinimumSimilarity">The lowest cosine similarity of a compared chunk, or null when nothing was compared.</param>
/// <param name="MedianSimilarity">The median cosine similarity of the compared chunks, or null when nothing was compared.</param>
/// <param name="Failure">Why the embedding provider could not be asked, for UNAVAILABLE, and null otherwise.</param>
public sealed record EmbeddingEquivalenceResult(EmbeddingEquivalenceVerdict Verdict, int ComparedChunks, double? MinimumSimilarity, double? MedianSimilarity, Exception? Failure = null)
{
    /// <summary>
    /// Nothing could be compared, e.g., since the data source holds no searchable chunk with a stored vector.
    /// </summary>
    public static readonly EmbeddingEquivalenceResult NOTHING_TO_COMPARE = new(EmbeddingEquivalenceVerdict.DIFFERENT, 0, null, null);

    /// <summary>
    /// The embedding provider could not be asked.
    /// </summary>
    /// <param name="failure">Why not.</param>
    /// <returns>The result.</returns>
    public static EmbeddingEquivalenceResult Unavailable(Exception failure) => new(EmbeddingEquivalenceVerdict.UNAVAILABLE, 0, null, null, failure);
}