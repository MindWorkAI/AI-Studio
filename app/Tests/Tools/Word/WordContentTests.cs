using AIStudio.Tools.Word;

using Markdig.Extensions.Footnotes;
using Markdig.Extensions.Mathematics;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

using Block = Markdig.Syntax.Block;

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
    public void AFormulaBetweenBracketsIsABlock()
    {
        var content = WordContent.Of("The energy:\n\\[\nE = mc^2\n+ 0\n\\]\nof Größe 日本.\n\n```latex\nx\n```");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(content.Texts, Is.EqualTo(new[] { "The energy:", "$$\nE = mc^2\n+ 0\n$$", "of Größe 日本.", "$$\nx\n$$" }), "Each text is that of its block, also behind a formula.");
            Assert.That(content.Blocks.OfType<MathBlock>().Count(), Is.EqualTo(2));
            Assert.That(content.ParseWritten("\\[\nx\n\\]").Single(), Is.TypeOf<MathBlock>(), "The model may write a formula in the same way.");
        }
    }

    [Test]
    public void TheContentKnowsEveryFormulaOfTheExport()
    {
        var content = WordContent.Of("With $a$, $a$, and $$b$$.\n\n- $$c$$\n\n| $d$ |\n|---|\n| **$e$** |\n\n\\[\nf\n\\]\n\nNo formula: `$x$`.[^1]\n\n[^1]: Note $g$.", "Written by AI: $h$.");
        var plan = new WordFillPlan(
            new Dictionary<string, WordSlotFill>(),
            new Dictionary<string, WordRegionFill> { ["R1"] = new(0, 0, [], [[new WordCellFill([], "Cell $i$"), new WordCellFill([], string.Empty)]]) },
            [],
            ["Anew:\n\n$$\na\n$$"]);

        WordFormula[] ofTheContent = [new("a", false), new("b", false), new("c", true), new("d", false), new("e", false), new("f", true), new("g", false), new("h", false)];
        using (Assert.EnterMultipleScope())
        {
            Assert.That(content.FormulasOf(null), Is.EquivalentTo(ofTheContent), "Each one counts once.");
            Assert.That(content.FormulasOf(plan), Is.EquivalentTo(ofTheContent.Concat([new("i", false), new("a", true)])), "The same formula on a line of its own is another one.");
        }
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

    [Test]
    public void WrittenMarkdownRefersToTheFootnotesOfTheContent()
    {
        var content = WordContent.Of("Mars is red.[^1] Venus is hot.[^hot]\n\n[^1]: Its dust holds iron oxide.\n\n[^hot]: Its air holds carbon dioxide.");

        var blocks = content.ParseWritten("Venus: hot.[^hot]");
        var link = InlinesOf<FootnoteLink>(blocks).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(blocks, Has.Count.EqualTo(1), "The definitions of the content stay out.");
            Assert.That(blocks[0], Is.TypeOf<ParagraphBlock>());
            Assert.That(link.Footnote, Is.SameAs(content.Footnotes!.OfType<Footnote>().Last()), "The footnote follows the text of the content.");
            Assert.That(link.Footnote.Order, Is.EqualTo(2), "It shows the number it has there, although the written Markdown refers to it first.");
        }
    }

    [Test]
    public void WrittenMarkdownRefersToTheTargetsOfTheLinksOfTheContent()
    {
        var content = WordContent.Of("See [NASA][nasa].\n\n[nasa]: https://example.org/nasa");

        var link = InlinesOf<LinkInline>(content.ParseWritten("Ask [the agency][nasa].")).Single();
        Assert.That(link.Url, Is.EqualTo("https://example.org/nasa"));
    }

    [Test]
    public void AFootnoteWhichTheContentLacksStaysText()
    {
        var content = WordContent.Of("Mars is red.[^1]\n\n[^1]: Its dust holds iron oxide.");

        var blocks = content.ParseWritten("Venus is hot.[^9]");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(InlinesOf<FootnoteLink>(blocks), Is.Empty);
            Assert.That(string.Concat(InlinesOf<LiteralInline>(blocks).Select(literal => literal.Content.ToString())), Does.Contain("[^9]"));
        }
    }

    /// <summary>
    /// Returns the inline elements of a kind within blocks, which Markdig finds only below a container of blocks or of inlines.
    /// </summary>
    private static List<T> InlinesOf<T>(IEnumerable<Block> blocks) where T : Inline => blocks
        .SelectMany(block => block is LeafBlock { Inline: { } inline } ? inline.Descendants<T>() : block.Descendants<T>())
        .ToList();

    [Test]
    public void TheNoticeThatAIGeneratedTheContentIsNoBlockOfIt()
    {
        var content = WordContent.Of("Mars is red.[^1]\n\n[^1]: Its dust holds iron oxide.\n\n", "**Written by AI.**");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(content.Texts, Is.EqualTo(new[] { "Mars is red.[^1]" }), "The model which places the blocks never reads the notice.");
            Assert.That(content.Disclosure.Select(block => block.GetType()), Is.EqualTo(new[] { typeof(ParagraphBlock) }), "The writer gets the notice apart.");
            Assert.That(content.Markdown, Is.EqualTo("Mars is red.[^1]\n\n[^1]: Its dust holds iron oxide.\n\n**Written by AI.**"), "An export which does not fill the template writes the notice at the end of the text.");
        }
    }

    [Test]
    public void ContentWithoutTheNoticeEndsWithItsText()
    {
        var content = WordContent.Of("Mars is red.");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(content.Disclosure, Is.Empty);
            Assert.That(content.Markdown, Is.EqualTo("Mars is red."));
        }
    }

    [Test]
    public void WrittenMarkdownWithoutDefinitionsStaysAsItIs()
    {
        var blocks = WordContent.Of("Mars is red.").ParseWritten("## Venus\n\nHot.\n\n---\n\nCloudy.");
        Assert.That(blocks.Select(block => block.GetType()), Is.EqualTo(new[] { typeof(HeadingBlock), typeof(ParagraphBlock), typeof(ParagraphBlock) }), "A line across the page stays out here as well.");
    }
}