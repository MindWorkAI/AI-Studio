using AIStudio.Tools;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks that an answer which opens a code fence without closing it ends where it ends, and that
/// whatever AI Studio puts below an answer stands on its own.
/// </summary>
/// <remarks>
/// A fence without its counterpart runs to the end of the document, so whatever is appended below an
/// answer is read as code instead of as Markdown. The chat never shows this, because it renders the
/// answer and the sources below it as two texts. A document is one text, and there an answer which
/// ends in an open fence takes the source list with it into a grey box.
/// </remarks>
[TestFixture]
public sealed class MarkdownTests
{
    [Test]
    public void AnOpenFenceGetsItsCounterpart()
    {
        var answer = Lines("Here is the code:", string.Empty, "```csharp", "var answer = 42;");

        Assert.That(Markdown.CloseOpenCodeFence(answer), Is.EqualTo(Lines(answer, "```")), "The fence is closed with the same three backticks which opened it.");
    }

    [Test]
    public void ALongerFenceIsClosedAtItsOwnLength()
    {
        // Four backticks are what a model writes when the block itself holds Markdown with code in
        // it. The three backticks inside are content then, not the end of the block:
        var answer = Lines("````markdown", "```csharp", "var answer = 42;", "```");

        Assert.That(Markdown.CloseOpenCodeFence(answer), Is.EqualTo(Lines(answer, "````")), "Only a fence of at least the opening length closes the block.");
    }

    [Test]
    public void ATildeFenceIsClosedWithTildes()
    {
        var answer = Lines("~~~", "var answer = 42;");

        Assert.That(Markdown.CloseOpenCodeFence(answer), Is.EqualTo(Lines(answer, "~~~")), "A block opened with tildes cannot be closed with backticks.");
    }

    [Test]
    public void AClosedFenceIsLeftAlone()
    {
        var answer = Lines("Here is the code:", string.Empty, "```csharp", "var answer = 42;", "```");

        Assert.That(Markdown.CloseOpenCodeFence(answer), Is.EqualTo(answer), "The usual case: the model closed its block itself.");
    }

    [Test]
    public void TextWithoutAnyFenceIsLeftAlone()
    {
        const string ANSWER = "Nothing in this answer opens a code block.";

        Assert.That(Markdown.CloseOpenCodeFence(ANSWER), Is.EqualTo(ANSWER));
    }

    [Test]
    public void AnEmptyTextIsLeftAlone()
    {
        Assert.That(Markdown.CloseOpenCodeFence(string.Empty), Is.Empty);
    }

    [Test]
    public void AnAppendedBlockFollowsABlankLine()
    {
        var answer = Lines("- first point", "- second point");

        Assert.That(Markdown.AppendBlock(answer, "**Notice**"), Is.EqualTo(Lines(answer, string.Empty, "**Notice**")), "Without the blank line, the block would continue the last item of the list.");
    }

    [Test]
    public void AnAppendedBlockStaysOutsideOfAnOpenFence()
    {
        var answer = Lines("```csharp", "var answer = 42;");

        Assert.That(Markdown.AppendBlock(answer, "**Notice**"), Is.EqualTo(Lines(answer, "```", string.Empty, "**Notice**")));
    }

    [Test]
    public void AnEmptyBlockLeavesTheTextAlone()
    {
        const string ANSWER = "Nothing goes below this answer.";

        Assert.That(Markdown.AppendBlock(ANSWER, string.Empty), Is.EqualTo(ANSWER));
    }

    [Test]
    public void AnEmptyTextGivesTheBlockAlone()
    {
        Assert.That(Markdown.AppendBlock(string.Empty, "**Notice**"), Is.EqualTo("**Notice**"), "With nothing above it, a blank line would only start the text with an empty line.");
    }

    [Test]
    public void ManyBlankLinesBecomeOne()
    {
        var answer = Lines("I'll look that up for you.", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, "**Berlin right now:** about 1 °C.");

        Assert.That(Markdown.CollapseBlankLines(answer), Is.EqualTo(Lines("I'll look that up for you.", string.Empty, "**Berlin right now:** about 1 °C.")), "The blank lines a model writes after thinking or between its tool calls read as one in the chat.");
    }

    [Test]
    public void BlankLinesWithSpacesCountAsBlank()
    {
        var answer = Lines("First paragraph.", " ", "\t", string.Empty, "Second paragraph.");

        Assert.That(Markdown.CollapseBlankLines(answer), Is.EqualTo(Lines("First paragraph.", string.Empty, "Second paragraph.")));
    }

    [Test]
    public void OneBlankLineStays()
    {
        var answer = Lines("First paragraph.", string.Empty, "Second paragraph.");

        Assert.That(Markdown.CollapseBlankLines(answer), Is.EqualTo(answer), "One blank line ends a paragraph, so it must stay.");
    }

    [Test]
    public void ACodeBlockKeepsItsBlankLines()
    {
        var code = Lines("```python", "def first():", "    pass", string.Empty, string.Empty, string.Empty, "def second():", "    pass", "```");
        var answer = Lines("Here is the code:", string.Empty, string.Empty, string.Empty, code, string.Empty, string.Empty, string.Empty, "That is all.");

        Assert.That(Markdown.CollapseBlankLines(answer), Is.EqualTo(Lines("Here is the code:", string.Empty, code, string.Empty, "That is all.")), "Inside a code block, every line belongs to the code.");
    }

    private static string Lines(params string[] lines) => string.Join('\n', lines);
}