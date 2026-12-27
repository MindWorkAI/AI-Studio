using AIStudio.Tools;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks how the formulas on lines of their own reach Pandoc, and Markdig for a Word template.
/// </summary>
[TestFixture]
public sealed class MarkdownFormulaBlocksTests
{
    [TestCase("$$", "$$")]
    [TestCase(@"\[", @"\]")]
    [TestCase("```latex", "```")]
    [TestCase("```tex", "```")]
    [TestCase("```math", "```")]
    [TestCase("~~~latex", "~~~")]
    public void AFormulaBecomesACodeBlockOfMath(string openingMarker, string closingMarker)
    {
        var prepared = MarkdownFormulaBlocks.ForPandoc($"The energy:\n{openingMarker}\nE = mc^2\n{closingMarker}\nfor every body.");

        Assert.That(prepared, Is.EqualTo("The energy:\n```math\nE = mc^2\n```\nfor every body."));
    }

    [Test]
    public void EveryLineOfAFormulaStays()
    {
        var prepared = MarkdownFormulaBlocks.ForPandoc("$$\n\\begin{aligned}\n  a &= b \\\\\n\n+ c\n- d\n\\end{aligned}\n$$");

        Assert.That(prepared, Is.EqualTo("```math\n\\begin{aligned}\n  a &= b \\\\\n+ c\n- d\n\\end{aligned}\n```\n"), "Only the empty line goes, since it would stop LaTeX.");
    }

    [Test]
    public void ALineBreakOfWindowsEndsALineAsWell()
    {
        Assert.That(MarkdownFormulaBlocks.ForPandoc("Größe 日本:\r\n\\[\r\na\r\n= b\r\n\\]\r\nText\r\n"), Is.EqualTo("Größe 日本:\r\n```math\na\n= b\n```\nText\r\n"));
    }

    [Test]
    public void BackticksWithinAFormulaDoNotEndIt()
    {
        Assert.That(MarkdownFormulaBlocks.ForPandoc("$$\n\\text{```} x\n$$"), Is.EqualTo("````math\n\\text{```} x\n````\n"));
    }

    [TestCase("$$", "$$")]
    [TestCase(@"\[", @"\]")]
    public void ForMarkdigAFormulaStandsBetweenDollars(string openingMarker, string closingMarker)
    {
        var prepared = MarkdownFormulaBlocks.ForMarkdig($"1. The energy:\n   {openingMarker}\n   E = mc^2\n\n   + 0\n   {closingMarker}\n2. Größe 日本");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(prepared, Is.EqualTo("1. The energy:\n   $$\n   E = mc^2\n   + 0\n   $$\n2. Größe 日本"));
            Assert.That(MarkdownFormulaBlocks.ForMarkdig(prepared), Is.EqualTo(prepared), "A prepared text may be prepared once more.");
        }
    }

    [TestCase("1. First:\n   $$\n   x\n   $$\n2. Second", 3)]
    [TestCase("- First:\n    $$\n    x\n    $$\n- Second", 2, Description = "Indented by more than the text of the item.")]
    [TestCase("10. First:\n  $$\n  x\n  $$\n11. Second", 4, Description = "Indented by less than the text of the item.")]
    [TestCase("1. First:\n\n   Text\nwhich goes on\n   $$\n   x\n   $$\n2. Second", 3)]
    [TestCase("- First\n  - Inner:\n    $$\n    x\n    $$\n  - Second", 4)]
    [TestCase("- First\n  - Inner\n\n  $$\n  x\n  $$\n- Second", 2, Description = "Behind the inner list.")]
    [TestCase("-\tFirst:\n\t$$\n\tx\n\t$$\n-\tSecond", 4)]
    [TestCase("1. First:\n   ```sh\nls\n   ```\n   $$\n   x\n   $$\n2. Second", 3, Description = "Behind code which starts further to the left.")]
    [TestCase("1. First:\n$$\nx\n$$\n2. Second", 0, Description = "On the level of the list.")]
    [TestCase("1. First\n\nText\n\n    $$\n    x\n    $$\nText", 0, Description = "Behind the list. Indented by four columns, it would be code.")]
    [TestCase("1. First\n# Heading\n    $$\n    x\n    $$\nText", 0)]
    [TestCase("In 2026.\n    $$\n    x\n    $$\nText", 0)]
    [TestCase("-5 degrees\n    $$\n    x\n    $$\nText", 0)]
    public void AFormulaStaysInItsListItem(string markdown, int indentation)
    {
        var before = markdown[..markdown.LastIndexOf('\n', markdown.IndexOf("$$", StringComparison.Ordinal))];
        var after = markdown[(markdown.LastIndexOf("$$", StringComparison.Ordinal) + 3)..];
        var spaces = new string(' ', indentation);

        Assert.That(MarkdownFormulaBlocks.ForPandoc(markdown), Is.EqualTo($"{before}\n{spaces}```math\n{spaces}x\n{spaces}```\n{after}"));
    }

    [TestCase("Hello, **world** with $x$ and $$y$$.\r\n\r\n\tcode\n")]
    [TestCase("```\n$$\nx\n$$\n```", Description = "Code.")]
    [TestCase("```latex\n\\documentclass{article}\n\\begin{document}\n\\end{document}\n```", Description = "A document, not a formula.")]
    [TestCase("The answer ends early:\n$$\nx", Description = "The formula never ends.")]
    [TestCase("The text \\[1\\] is a note.")]
    [TestCase("")]
    public void AnyOtherTextStaysAsItIs(string markdown) => Assert.That(MarkdownFormulaBlocks.ForPandoc(markdown), Is.EqualTo(markdown));
}