using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks when a run has to ask before it removes documents from the index.
/// </summary>
[TestFixture]
public sealed class IndexRemovalGuardTests
{
    [TestCase(10_000, 99, ExpectedResult = false)]
    [TestCase(400, 99, ExpectedResult = false)]
    [TestCase(10_000, 1_999, ExpectedResult = false)]
    [TestCase(10_000, 2_000, ExpectedResult = true)]
    [TestCase(400, 100, ExpectedResult = true)]
    [TestCase(100, 100, ExpectedResult = true)]
    public bool OnlyAManyAndALargeShareAreAskedAbout(int indexedCount, int removalCount) => IndexRemovalGuard.IsMassRemoval(indexedCount, removalCount);

    /// <summary>
    /// Few files with many chunks, such as large books, cost as much to embed again as many small ones.
    /// </summary>
    [TestCase(16, 16, 600, 600, ExpectedResult = true)]
    [TestCase(16, 16, 499, 499, ExpectedResult = false)]
    [TestCase(16, 3, 10_000, 500, ExpectedResult = false)]
    [TestCase(16, 4, 2_500, 500, ExpectedResult = true)]
    [TestCase(400, 100, 400, 100, ExpectedResult = true)]
    public bool ManyChunksAndALargeShareOfThemAreAskedAbout(int indexedCount, int removalCount, long indexedChunks, long removedChunks) => IndexRemovalGuard.IsMassRemoval(indexedCount, removalCount, new(indexedChunks, removedChunks));

    [Test]
    public void AMassRemovalIsHeldBackUntilExactlyItWasApproved()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(IndexRemovalGuard.Decide(1_000, 500, null), Is.EqualTo(IndexRemovalDecision.HOLD_BACK));
            Assert.That(IndexRemovalGuard.Decide(1_000, 500, 500), Is.EqualTo(IndexRemovalDecision.PROCEED));
            Assert.That(IndexRemovalGuard.Decide(1_000, 600, 500), Is.EqualTo(IndexRemovalDecision.HOLD_BACK), "The approval counted for another number.");
            Assert.That(IndexRemovalGuard.Decide(1_000, 10, null), Is.EqualTo(IndexRemovalDecision.PROCEED));
            Assert.That(IndexRemovalGuard.Decide(16, 16, null, new(600, 600)), Is.EqualTo(IndexRemovalDecision.HOLD_BACK));
            Assert.That(IndexRemovalGuard.Decide(16, 16, 16, new(600, 600)), Is.EqualTo(IndexRemovalDecision.PROCEED), "The approval counts for the number of files.");
        }
    }
}