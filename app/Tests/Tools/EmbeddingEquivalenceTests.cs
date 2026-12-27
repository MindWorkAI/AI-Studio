using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks when stored vectors and the ones an embedding provider makes of the same texts now count as alike.
/// </summary>
/// <remarks>
/// The same model served elsewhere makes vectors which differ in their last digits, and an index
/// should survive that. Another model, or the same one cutting long texts short, must not: its vectors
/// would be searched next to the stored ones, and the search would find the wrong passages.
/// </remarks>
[TestFixture]
public sealed class EmbeddingEquivalenceTests
{
    private static readonly IReadOnlyList<float>[] STORED =
    [
        [0.6f, 0.8f, 0f],
        [0f, 0.6f, 0.8f],
        [0.8f, 0f, 0.6f],
    ];

    [Test]
    public void TheSameVectorsAreEquivalent()
    {
        var result = EmbeddingEquivalence.Judge(STORED, STORED);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Verdict, Is.EqualTo(EmbeddingEquivalenceVerdict.EQUIVALENT));
            Assert.That(result.ComparedChunks, Is.EqualTo(3));
            Assert.That(result.MinimumSimilarity, Is.EqualTo(1).Within(1e-6));
        }
    }

    [Test]
    public void TheRoundingOfAnotherEngineIsEquivalent()
    {
        IReadOnlyList<float>[] rounded =
        [
            [0.6001f, 0.7999f, 0.0001f],
            [0.0002f, 0.5998f, 0.8001f],
            [0.7999f, 0.0001f, 0.6002f],
        ];

        Assert.That(EmbeddingEquivalence.Judge(STORED, rounded).Verdict, Is.EqualTo(EmbeddingEquivalenceVerdict.EQUIVALENT), "Another engine or number format changes the last digits, not where a vector points.");
    }

    [Test]
    public void VectorsOfAnotherLengthAreEquivalent()
    {
        var longer = STORED.Select(vector => (IReadOnlyList<float>)vector.Select(value => value * 3).ToList()).ToList();

        Assert.That(EmbeddingEquivalence.Judge(STORED, longer).Verdict, Is.EqualTo(EmbeddingEquivalenceVerdict.EQUIVALENT), "The vector store compares by angle, so a provider which does not scale its vectors to length 1 searches the same.");
    }

    [Test]
    public void AnotherModelIsDifferent()
    {
        var opposite = STORED.Select(vector => (IReadOnlyList<float>)vector.Select(value => -value).ToList()).ToList();

        Assert.That(EmbeddingEquivalence.Judge(STORED, opposite).Verdict, Is.EqualTo(EmbeddingEquivalenceVerdict.DIFFERENT));
    }

    [Test]
    public void OneDifferentChunkIsEnough()
    {
        IReadOnlyList<float>[] oneCutShort = [STORED[0], STORED[1], [0.6f, 0f, 0.8f]];
        var result = EmbeddingEquivalence.Judge(STORED, oneCutShort);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Verdict, Is.EqualTo(EmbeddingEquivalenceVerdict.DIFFERENT), "A provider which cuts long texts short differs on a few chunks only. An average would hide them.");
            Assert.That(result.MedianSimilarity, Is.EqualTo(1).Within(1e-6));
            Assert.That(result.MinimumSimilarity, Is.LessThan(EmbeddingEquivalence.MIN_COSINE_SIMILARITY));
        }
    }

    [Test]
    public void VectorsOfAnotherSizeAreDifferent()
    {
        IReadOnlyList<float>[] stored = [[1f, 0f]];
        IReadOnlyList<float>[] current = [[1f, 0f, 0f]];
        var result = EmbeddingEquivalence.Judge(stored, current);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Verdict, Is.EqualTo(EmbeddingEquivalenceVerdict.DIFFERENT), "Vectors of another size come from another model, and the vector store would refuse them anyway.");
            Assert.That(result.MinimumSimilarity, Is.Zero);
        }
    }

    [Test]
    public void NothingToCompareIsDifferent()
    {
        var result = EmbeddingEquivalence.Judge([], []);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Verdict, Is.EqualTo(EmbeddingEquivalenceVerdict.DIFFERENT), "Without a single pair, nothing speaks for keeping the index.");
            Assert.That(result.ComparedChunks, Is.Zero);
            Assert.That(result.MinimumSimilarity, Is.Null);
            Assert.That(result.MedianSimilarity, Is.Null);
        }
    }

    [Test]
    public void TheMedianOfAnEvenCountLiesBetweenTheMiddleTwo()
    {
        IReadOnlyList<float>[] stored = [[1f, 0f], [1f, 0f], [1f, 0f], [1f, 0f]];
        IReadOnlyList<float>[] current = [[1f, 0f], [0.8f, 0.6f], [0.6f, 0.8f], [0f, 1f]];
        var result = EmbeddingEquivalence.Judge(stored, current);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.MedianSimilarity, Is.EqualTo(0.7).Within(1e-6));
            Assert.That(result.MinimumSimilarity, Is.Zero.Within(1e-6));
        }
    }
}