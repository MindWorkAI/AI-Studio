using AIStudio.Tools.DocumentSegments;

namespace AIStudio.Tests.Tools.DocumentSegments;

/// <summary>
/// Checks what the results tell about the segments of a document.
/// </summary>
[TestFixture]
public sealed class SegmentResultsTests
{
    [Test]
    public void OnlyANewTextCountsAsChanged()
    {
        var results = new SegmentResults(new Dictionary<string, SegmentOutcome>
        {
            ["Teh <1>first</1> sentence."] = SegmentOutcome.Transformed("The <1>first</1> sentence."),
            ["The second sentence."] = SegmentOutcome.Transformed("The second sentence."),
            ["Teh third sentence, attack."] = SegmentOutcome.Transformed("The third sentence, [Notice].") with { WithNotices = Words("Teh third sentence, [Notice].") },
            ["The fourth sentence, attack."] = SegmentOutcome.Transformed("The fourth sentence, [Notice].") with { WithNotices = Words("The fourth sentence, [Notice].") },
            ["A filtered sentence."] = new(SegmentStatus.FILTERED, null, Words("[Notice]")),
            ["A failed sentence."] = SegmentOutcome.FAILED,
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(results.CountOf(SegmentStatus.TRANSFORMED), Is.EqualTo(4), "A model worked on these sentences.");
            Assert.That(results.CountChanged(), Is.EqualTo(2), "A sentence returned as it was stays unchanged, and a notice is no work of the model.");
            Assert.That(results.CountWithNotices(), Is.EqualTo(3));
        }
    }

    [Test]
    public void ASegmentWithoutAnAnswerGetsItsNoticesAllTheSame()
    {
        var withNotices = Words("A failed sentence, [Notice].");
        var results = new SegmentResults(new Dictionary<string, SegmentOutcome>
        {
            ["A failed sentence, attack."] = SegmentOutcome.FAILED with { WithNotices = withNotices },
            ["A failed sentence."] = SegmentOutcome.FAILED,
            ["The same sentence."] = SegmentOutcome.Transformed("The same sentence."),
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(results.TryGetReplacement(new(Words("A failed sentence, attack.")), out var replacement), Is.True, "The new document would hold the passage.");
            Assert.That(replacement, Is.EqualTo(new SegmentReplacement("A failed sentence, [Notice].", withNotices, IsTransformed: false)));
            Assert.That(results.TryGetReplacement(new(Words("A failed sentence.")), out _), Is.False);
            Assert.That(results.TryGetReplacement(new(Words("The same sentence.")), out _), Is.False, "Only a segment with other words is written anew.");
        }
    }

    [Test]
    public void ADifferenceInCaseCountsAsChanged()
    {
        var results = new SegmentResults(new Dictionary<string, SegmentOutcome>
        {
            ["the end."] = SegmentOutcome.Transformed("The end."),
        });

        Assert.That(results.CountChanged(), Is.EqualTo(1));
    }

    private static TaggedText Words(string words) => new TaggedTextBuilder().Words(words).Build();
}