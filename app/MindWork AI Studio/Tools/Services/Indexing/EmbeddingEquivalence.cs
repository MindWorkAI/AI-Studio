namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// Judges whether stored vectors and the ones an embedding provider makes of the same texts now are alike enough to keep an index.
/// </summary>
/// <remarks>
/// Bit for bit, the vectors of one model are the same only behind a proxy, such as a gateway in front
/// of the same server. The same model served by another engine, with another number format or on
/// other hardware, makes vectors which differ in their last digits. So the cosine similarity of every
/// pair has to reach MIN_COSINE_SIMILARITY, which is the measure the vector store searches by as well:
/// whether a provider scales its vectors to length 1 changes nothing.
///
/// Every pair has to reach it, not their average: a provider which cuts long texts short differs on a
/// few chunks only, and an average would hide them.
/// </remarks>
internal static class EmbeddingEquivalence
{
    /// <summary>
    /// The lowest cosine similarity a pair of vectors may have for an index to stay.
    /// </summary>
    /// <remarks>
    /// High enough to turn away another model, a model with another pooling, or a strongly quantized
    /// one, whose search results would shift. Low enough for the rounding of another engine or number
    /// format.
    /// </remarks>
    public const double MIN_COSINE_SIMILARITY = 0.999;

    /// <summary>
    /// Judges pairs of vectors made of the same texts.
    /// </summary>
    /// <param name="storedVectors">The stored vectors.</param>
    /// <param name="currentVectors">The vectors the embedding provider makes now, in the same order.</param>
    /// <returns>The verdict, with how alike the pairs are.</returns>
    public static EmbeddingEquivalenceResult Judge(IReadOnlyList<IReadOnlyList<float>> storedVectors, IReadOnlyList<IReadOnlyList<float>> currentVectors)
    {
        if (storedVectors.Count != currentVectors.Count)
            throw new ArgumentException("Both lists of vectors have to hold one vector per text.", nameof(currentVectors));

        if (storedVectors.Count == 0)
            return EmbeddingEquivalenceResult.NOTHING_TO_COMPARE;

        var similarities = storedVectors
            .Select((storedVector, index) => CosineSimilarity(storedVector, currentVectors[index]))
            .Order()
            .ToList();

        var minimum = similarities[0];
        var middle = similarities.Count / 2;
        var median = similarities.Count % 2 is 1 ? similarities[middle] : (similarities[middle - 1] + similarities[middle]) / 2;
        var verdict = minimum >= MIN_COSINE_SIMILARITY ? EmbeddingEquivalenceVerdict.EQUIVALENT : EmbeddingEquivalenceVerdict.DIFFERENT;

        return new(verdict, similarities.Count, minimum, median);
    }

    /// <summary>
    /// The cosine of the angle between two vectors.
    /// </summary>
    /// <remarks>
    /// Vectors of different sizes, or one without any length, count as not alike at all, as does a
    /// pair whose similarity is no number.
    /// </remarks>
    /// <param name="first">One vector.</param>
    /// <param name="second">The other one.</param>
    /// <returns>The similarity, between -1 and 1.</returns>
    private static double CosineSimilarity(IReadOnlyList<float> first, IReadOnlyList<float> second)
    {
        if (first.Count != second.Count || first.Count == 0)
            return 0;

        double dotProduct = 0, firstSquares = 0, secondSquares = 0;
        for (var index = 0; index < first.Count; index++)
        {
            dotProduct += (double)first[index] * second[index];
            firstSquares += (double)first[index] * first[index];
            secondSquares += (double)second[index] * second[index];
        }

        if (firstSquares <= 0 || secondSquares <= 0)
            return 0;

        var similarity = dotProduct / (Math.Sqrt(firstSquares) * Math.Sqrt(secondSquares));
        return double.IsFinite(similarity) ? similarity : 0;
    }
}