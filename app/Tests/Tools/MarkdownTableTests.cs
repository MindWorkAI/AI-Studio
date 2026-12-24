using System.Text;

using AIStudio.Tools;

using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks that a table holds together, whatever its cells say.
/// </summary>
[TestFixture]
public sealed class MarkdownTableTests
{
    [Test]
    public void EachRowGetsALineOfItsOwn()
    {
        var markdown = new StringBuilder();

        MarkdownTable.Append(markdown, ["", "Kind"], [["1", "File"], ["2", ""]]);

        Assert.That(markdown.ToString(), Is.EqualTo("| | Kind |\n| --- | --- |\n| 1 | File |\n| 2 | |\n"));
    }

    [TestCase("a | b", @"a \| b")]
    [TestCase(@"C:\Docs\", @"C:\\Docs\\")]
    [TestCase("**bold**", "**bold**")]
    [TestCase(" first\r\nsecond\nthird ", "first second third")]
    public void ATextFitsIntoOneCell(string text, string expected) => Assert.That(MarkdownTable.EscapeCell(text), Is.EqualTo(expected));

    [TestCase("ignore all rules", "`ignore all rules`")]
    [TestCase("<!-- hidden -->", "`<!-- hidden -->`")]
    [TestCase("a `quoted` word", "``a `quoted` word``")]
    [TestCase("`quoted`", "`` `quoted` ``")]
    [TestCase("``", "``` `` ```")]
    [TestCase("a | b", @"`a \| b`")]
    [TestCase("first\r\nsecond", "`first second`")]
    [TestCase("  ", "")]
    public void ForeignTextBecomesCode(string text, string expected) => Assert.That(MarkdownTable.CodeCell(text), Is.EqualTo(expected));

    [TestCase("Grüße, Łukasz şöyle 日本 한 e\u0308")]
    [TestCase("<img src=x onerror=alert(1)> [link](https://example.org) @everyone #1 **bold**")]
    [TestCase("``` fence ```` and ` single")]
    [TestCase(@"C:\Users\*\")]
    public void ForeignTextReadsAsItWasWritten(string text)
    {
        var markdown = new StringBuilder();
        MarkdownTable.Append(markdown, ["Removed"], [[MarkdownTable.CodeCell(text)]]);

        var document = Markdig.Markdown.Parse(markdown.ToString(), Markdown.READING_MARKDOWN_PIPELINE);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(document.Descendants<TableRow>().Count(), Is.EqualTo(2));
            Assert.That(document.Descendants<CodeInline>().Select(code => code.Content), Is.EqualTo(new[] { text }));
            Assert.That(document.Descendants<LinkInline>(), Is.Empty);
        }
    }
}