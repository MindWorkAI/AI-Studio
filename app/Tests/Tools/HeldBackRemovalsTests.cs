using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks which removal a data source holds back, and for which number the user's agreement counts.
/// </summary>
[TestFixture]
public sealed class HeldBackRemovalsTests
{
    private const string DATA_SOURCE_ID = "5d1c2b3a-4e5f-4a6b-8c7d-9e0f1a2b3c4d";

    private const string OTHER_DATA_SOURCE_ID = "6e2d3c4b-5f6a-4b7c-9d8e-0f1a2b3c4d5e";

    [Test]
    public void NothingCanBeApprovedBeforeARemovalWasHeldBack()
    {
        var removals = new HeldBackRemovals();

        Assert.That(removals.Approve(DATA_SOURCE_ID, 500), Is.False);
    }

    [Test]
    public void AnApprovedRemovalGoesAheadOnce()
    {
        var removals = new HeldBackRemovals();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(removals.Decide(DATA_SOURCE_ID, 1_000, 500), Is.EqualTo(IndexRemovalDecision.HOLD_BACK));
            Assert.That(removals.Decide(DATA_SOURCE_ID, 1_000, 500), Is.EqualTo(IndexRemovalDecision.HOLD_BACK), "Nobody agreed yet.");
            Assert.That(removals.Approve(DATA_SOURCE_ID, 500), Is.True);
            Assert.That(removals.Decide(DATA_SOURCE_ID, 1_000, 500), Is.EqualTo(IndexRemovalDecision.PROCEED));
            Assert.That(removals.Approve(DATA_SOURCE_ID, 500), Is.False, "The removal went ahead, so nothing waits anymore.");
        }
    }

    [Test]
    public void AnApprovalCountsForTheNumberHeldBackOnly()
    {
        var removals = new HeldBackRemovals();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(removals.Decide(DATA_SOURCE_ID, 1_000, 500), Is.EqualTo(IndexRemovalDecision.HOLD_BACK));
            Assert.That(removals.Approve(DATA_SOURCE_ID, 400), Is.False, "The user read another number.");
            Assert.That(removals.Approve(DATA_SOURCE_ID, 500), Is.True);
            Assert.That(removals.Decide(DATA_SOURCE_ID, 1_000, 600), Is.EqualTo(IndexRemovalDecision.HOLD_BACK), "More files went since the user agreed.");
            Assert.That(removals.Decide(DATA_SOURCE_ID, 1_000, 500), Is.EqualTo(IndexRemovalDecision.HOLD_BACK), "The agreement was gone with the other number.");
        }
    }

    [Test]
    public void AFewFilesWithManyChunksAreHeldBackAsWell()
    {
        var removals = new HeldBackRemovals();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(removals.Decide(DATA_SOURCE_ID, 16, 16, new(600, 600)), Is.EqualTo(IndexRemovalDecision.HOLD_BACK));
            Assert.That(removals.Approve(DATA_SOURCE_ID, 16), Is.True, "The user agrees to the number of files.");
            Assert.That(removals.Decide(DATA_SOURCE_ID, 16, 16, new(600, 600)), Is.EqualTo(IndexRemovalDecision.PROCEED));
        }
    }

    [Test]
    public void ASmallRemovalForgetsWhatWasHeldBack()
    {
        var removals = new HeldBackRemovals();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(removals.Decide(DATA_SOURCE_ID, 1_000, 500), Is.EqualTo(IndexRemovalDecision.HOLD_BACK));
            Assert.That(removals.Decide(DATA_SOURCE_ID, 1_000, 3), Is.EqualTo(IndexRemovalDecision.PROCEED), "Most files came back, e.g. with the branch of before.");
            Assert.That(removals.Approve(DATA_SOURCE_ID, 500), Is.False, "The question is answered by itself.");
        }
    }

    [Test]
    public void EveryDataSourceIsAskedAboutOnItsOwn()
    {
        var removals = new HeldBackRemovals();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(removals.Decide(DATA_SOURCE_ID, 1_000, 500), Is.EqualTo(IndexRemovalDecision.HOLD_BACK));
            Assert.That(removals.Decide(OTHER_DATA_SOURCE_ID, 1_000, 500), Is.EqualTo(IndexRemovalDecision.HOLD_BACK));
            Assert.That(removals.Approve(DATA_SOURCE_ID, 500), Is.True);
            Assert.That(removals.Decide(OTHER_DATA_SOURCE_ID, 1_000, 500), Is.EqualTo(IndexRemovalDecision.HOLD_BACK), "The user agreed for another data source.");
            Assert.That(removals.Decide(DATA_SOURCE_ID.ToUpperInvariant(), 1_000, 500), Is.EqualTo(IndexRemovalDecision.PROCEED), "Ids are compared as everywhere else, ignoring their case.");
        }
    }
}