using AIStudio.Tools.Word;

namespace AIStudio.Tests.Tools.Word;

/// <summary>
/// Checks how the content of an export into a Word template splits into the blocks which a model places.
/// </summary>
[TestFixture]
public sealed class WordContentTests
{
    [Test]
    public void LinesAcrossThePageAreNoBlocks()
    {
        var content = WordContent.Of("Mars is red.\n\n---\n\nEarth is blue.\n\n* * *\n\n## Moons");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(content.Texts, Is.EqualTo(new[] { "Mars is red.", "Earth is blue.", "## Moons" }), "The writer leaves them out anyway, so the model need not place them.");
            Assert.That(content.Blocks, Has.Count.EqualTo(content.Texts.Count));
        }
    }

    [Test]
    public void AHeadingUnderlinedWithDashesStaysABlock()
    {
        Assert.That(WordContent.Of("Mars\n----\n\nClose to Earth.").Texts, Is.EqualTo(new[] { "Mars\n----", "Close to Earth." }));
    }

    [Test]
    public void FootnotesAndTargetsOfLinksAreNoBlocks()
    {
        var content = WordContent.Of("Mars is red.[^1] See [NASA][nasa].\n\n[nasa]: https://example.org/nasa\n\n[^1]: Its dust holds iron oxide.");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(content.Texts, Is.EqualTo(new[] { "Mars is red.[^1] See [NASA][nasa]." }));
            Assert.That(content.Footnotes, Is.Not.Null);
        }
    }
}