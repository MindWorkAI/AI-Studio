using AIStudio.Chat;
using AIStudio.Tools;
using AIStudio.Tools.ToolCallingSystem;

using Markdig.Syntax;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks that an answer leaves AI Studio together with the sources it rests on.
/// </summary>
/// <remarks>
/// The sources under an answer come from AI Studio, not from the model, so they are not part of the
/// text a file writer reads. With RAG and web search in v26.9.1 that is most of what makes an answer
/// checkable: a document which says a page was read, without saying which one, is worth little to
/// whoever receives it. The chat renders the answer and the sources as two texts, which hides every
/// way the one can run into the other -- an open code fence above all. A document has no such seam.
/// </remarks>
[TestFixture]
public sealed class ContentExtensionsTests
{
    private static readonly Source TOOL_SOURCE = new("Search result", "https://example.org/search", SourceOrigin.TOOL);

    [Test]
    public void TheSourcesFollowTheAnswer()
    {
        var content = TextWith("The answer of the model ends here.", TOOL_SOURCE);

        var found = content.TryGetExportMarkdown(out var markdown);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found, Is.True);
            Assert.That(markdown, Does.EndWith(content.Sources.ToExportMarkdown()), "What the chat shows below the answer is what the file holds below it.");
            Assert.That(TopLevelBlocksOf(markdown), Is.EqualTo(new[] { "ParagraphBlock", "h1", "h2", "ListBlock" }), "The answer stays a paragraph of its own; the source list starts under its own heading.");
        }
    }

    [Test]
    public void AnAnswerEndingInATableKeepsIt()
    {
        var content = TextWith(Lines(
            "Here are the numbers:",
            string.Empty,
            "| Quarter | Revenue |",
            "|---|---|",
            "| Q1 | 100 |"), TOOL_SOURCE);

        var found = content.TryGetExportMarkdown(out var markdown);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found, Is.True);
            Assert.That(TopLevelBlocksOf(markdown), Is.EqualTo(new[] { "ParagraphBlock", "Table", "h1", "h2", "ListBlock" }), "The table ends where it ended; the headings below it are not two more rows.");
        }
    }

    [Test]
    public void AnAnswerLeavesWithoutTheBlankLinesOfItsRounds()
    {
        var content = TextWith(Lines(
            "I'll look that up for you.",
            string.Empty,
            string.Empty,
            string.Empty,
            string.Empty,
            string.Empty,
            "**Berlin right now:** about 1 °C."), TOOL_SOURCE);

        content.TryGetExportMarkdown(out var markdown);

        Assert.That(markdown, Does.StartWith(Lines("I'll look that up for you.", string.Empty, "**Berlin right now:** about 1 °C.")), "The chat shows the text before and after a tool call with one blank line between them, so the clipboard does as well.");
    }

    [Test]
    public void AnAnswerEndingInAListKeepsIt()
    {
        var content = TextWith(Lines(
            "Three points:",
            string.Empty,
            "- one",
            "- two",
            "- three"), TOOL_SOURCE);

        var found = content.TryGetExportMarkdown(out var markdown);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found, Is.True);
            Assert.That(TopLevelBlocksOf(markdown), Is.EqualTo(new[] { "ParagraphBlock", "ListBlock", "h1", "h2", "ListBlock" }), "Two lists, not one: the sources do not become the fourth point of the answer.");
        }
    }

    [Test]
    public void AnOpenCodeFenceDoesNotSwallowTheSources()
    {
        // Either the model forgot the closing fence, or the answer was cut short. Both happen, and
        // in a document both would turn everything below into code:
        var content = TextWith(Lines(
            "Here is the code:",
            string.Empty,
            "```csharp",
            "var answer = 42;"), TOOL_SOURCE);

        var found = content.TryGetExportMarkdown(out var markdown);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found, Is.True);
            Assert.That(TopLevelBlocksOf(markdown), Is.EqualTo(new[] { "ParagraphBlock", "FencedCodeBlock", "h1", "h2", "ListBlock" }), "The code block is closed for the model, so the sources stand below it instead of inside it.");
        }
    }

    [Test]
    public void WithoutSourcesNothingIsAdded()
    {
        const string ANSWER = "  An answer nobody had to look anything up for.  ";
        var content = TextWith(ANSWER);

        var found = content.TryGetExportMarkdown(out var markdown);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found, Is.True);
            Assert.That(markdown, Is.EqualTo(ANSWER.Trim()), "The everyday case: no heading, no empty line, nothing anybody has to explain.");
        }
    }

    [Test]
    public void WithoutAnAnswerTheSourcesStandAlone()
    {
        var content = TextWith(string.Empty, TOOL_SOURCE);

        var found = content.TryGetExportMarkdown(out var markdown);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found, Is.True);
            Assert.That(markdown, Is.EqualTo(content.Sources.ToExportMarkdown()), "Nothing above the heading means no empty line above it either.");
        }
    }

    [Test]
    public void APictureHasNothingToExport()
    {
        IContent picture = new ContentImage
        {
            SourceType = ContentImageSource.URL,
            Source = "https://example.org/picture.png",
            Sources = [TOOL_SOURCE],
        };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(picture.TryGetExportMarkdown(out var markdown), Is.False, "There is no text document for a picture, so the caller hears no and says so.");
            Assert.That(markdown, Is.Empty, "A file writer must not put an excuse into the file it writes.");
        }
    }

    [Test]
    public void TheTableReadingStaysTheTextOfTheModel()
    {
        const string ANSWER = "  An answer with a source hanging on it.  ";
        var content = TextWith(ANSWER, TOOL_SOURCE);

        var found = content.TryGetMarkdownText(out var markdown);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found, Is.True);
            Assert.That(markdown, Is.EqualTo(ANSWER), "Neither trimmed nor extended: whoever reads a table out of a message wants what the model wrote and nothing else.");
        }
    }

    [Test]
    public void ATableExportCarriesNoSources()
    {
        var content = TextWith(Lines(
            "| Quarter | Revenue |",
            "|---|---|",
            "| Q1 | 100 |"), TOOL_SOURCE);

        var tables = FilesOf(content);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tables, Has.Count.EqualTo(1), "One table in the message, one table offered for it.");
            Assert.That(content.ToExportContent(tables[0]), Is.EqualTo(tables[0].Content), "A data table has no column a link list would fit into.");
        }
    }

    [Test]
    public void AMarkdownBlockCarriesTheSourcesVisibly()
    {
        var content = TextWith(Lines(
            "Here are your notes:",
            string.Empty,
            "```markdown",
            "# Notes",
            string.Empty,
            "The notes.",
            "```"), TOOL_SOURCE);

        var exported = content.ToExportContent(FilesOf(content).Single());

        Assert.That(TopLevelBlocksOf(exported), Is.EqualTo(new[] { "h1", "ParagraphBlock", "h1", "h2", "ListBlock" }), "The notes without the text around them, followed by the source list just as the entire answer carries it.");
    }

    [Test]
    public void AWebPageCarriesTheSourcesInAComment()
    {
        var content = TextWith(Lines(
            "```html",
            "<!DOCTYPE html>",
            "<html><body><p>Hello</p></body></html>",
            "```"), TOOL_SOURCE);

        var file = FilesOf(content).Single();
        var exported = content.ToExportContent(file);
        var appended = exported[file.Content.Length..].Trim();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exported, Does.StartWith(file.Content), "The page stays as the model wrote it.");
            Assert.That(appended, Does.StartWith("<!--").And.EndWith("-->"), "Below the page stands one comment and nothing a browser would show.");
            Assert.That(appended, Does.Contain(TOOL_SOURCE.URL));
        }
    }

    [Test]
    public void ALatexBlockCarriesTheSourcesInComments()
    {
        var content = TextWith(Lines(
            "```latex",
            @"\section{Results}",
            "```"), TOOL_SOURCE);

        var file = FilesOf(content).Single();
        var exported = content.ToExportContent(file);
        var appended = exported[file.Content.Length..].Trim();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exported, Does.StartWith(file.Content), "The document stays as the model wrote it.");
            Assert.That(appended.Split('\n'), Has.All.StartWith("%"), "A line LaTeX would read could stop the whole run.");
            Assert.That(appended, Does.Contain(TOOL_SOURCE.URL));
        }
    }

    [Test]
    public void CodeCarriesNoSources()
    {
        var content = TextWith(Lines(
            "```python",
            "import sys",
            "print(sys.argv)",
            "```"), TOOL_SOURCE);

        var file = FilesOf(content).Single();

        Assert.That(content.ToExportContent(file), Is.EqualTo("import sys\nprint(sys.argv)\n"), "A program is meant for its interpreter; the only thing we add is the line break its last line lacks.");
    }

    [Test]
    public void CodeWhichEndsWithALineBreakGetsNoSecondOne()
    {
        var file = new MessageFile(1, Position: 0, string.Empty, FileExportFormat.SOURCE_CODE, SourceCodeLanguages.FromCodeFenceLanguage("python"), "print(42)\n");

        Assert.That(TextWith(string.Empty).ToExportContent(file), Is.EqualTo("print(42)\n"));
    }

    [TestCase("import sys\r\nprint(sys.argv)")]
    [TestCase("import sys\r\nprint(sys.argv)\r\n")]
    [TestCase("import sys\rprint(sys.argv)")]
    public void CodeNeverMixesLineEndings(string code)
    {
        var file = new MessageFile(1, Position: 0, string.Empty, FileExportFormat.SOURCE_CODE, SourceCodeLanguages.FromCodeFenceLanguage("python"), code);

        Assert.That(TextWith(string.Empty).ToExportContent(file), Is.EqualTo("import sys\nprint(sys.argv)\n"), "Every line ends with LF, whatever line breaks the code came with.");
    }

    [TestCase("@echo off\necho done")]
    [TestCase("@echo off\r\necho done\r\n")]
    [TestCase("@echo off\recho done")]
    public void ABatchFileNeverMixesLineEndings(string code)
    {
        var file = new MessageFile(1, Position: 0, string.Empty, FileExportFormat.SOURCE_CODE, SourceCodeLanguages.FromCodeFenceLanguage("bat"), code);

        Assert.That(TextWith(string.Empty).ToExportContent(file), Is.EqualTo("@echo off\r\necho done\r\n"), "Every line ends with CR LF, whatever line breaks the code came with.");
    }

    [TestCase("python", "print('a\fb\u2028c')", "print('a\fb\u2028c')\n")]
    [TestCase("bat", "echo a\fb\u2028c", "echo a\fb\u2028c\r\n")]
    public void AFormFeedOrALineSeparatorStaysInItsLine(string language, string code, string expected)
    {
        var file = new MessageFile(1, Position: 0, string.Empty, FileExportFormat.SOURCE_CODE, SourceCodeLanguages.FromCodeFenceLanguage(language), code);

        Assert.That(TextWith(string.Empty).ToExportContent(file), Is.EqualTo(expected), "Markdown breaks lines only at LF and CR, and so does the file.");
    }

    [Test]
    public void ABatchFileEndsItsLinesTheWindowsWay()
    {
        var content = TextWith(Lines(
            "```bat",
            "@echo off",
            ":again",
            "goto again",
            "```"));

        var file = FilesOf(content).Single();

        Assert.That(content.ToExportContent(file), Is.EqualTo("@echo off\r\n:again\r\ngoto again\r\n"), "The command prompt misses jump labels in a file whose lines end with LF alone.");
    }

    [TestCase("markdown")]
    [TestCase("html")]
    [TestCase("latex")]
    public void WithoutSourcesACodeBlockStaysAsTheModelWroteIt(string language)
    {
        var content = TextWith(Lines($"```{language}", "The content.", "```"));

        var file = FilesOf(content).Single();

        Assert.That(content.ToExportContent(file), Is.EqualTo(file.Content), "No comment, no heading, no empty line.");
    }

    [Test]
    public void ANoteOfAIStudioWrittenByTheModelDoesNotLeave()
    {
        var content = TextWith($"{ToolCallHistoryNote.START_TAG}\nTool calls:\n- web_search {{\"query\":\"weather\"}}\n{ToolCallHistoryNote.END_TAG}\n\nThe answer.", TOOL_SOURCE);

        content.TryGetExportMarkdown(out var markdown);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(markdown, Does.Not.Contain(ToolCallHistoryNote.START_TAG), "An answer stored with such a note leaves without it, through the clipboard and every file.");
            Assert.That(markdown, Does.StartWith("The answer."));
        }
    }

    [Test]
    public void TheThinkingOfAnOlderAnswerDoesNotLeave()
    {
        var content = TextWith("[THINK]Let me consider this.[/THINK]\n\nThe answer.", TOOL_SOURCE);

        content.TryGetExportMarkdown(out var markdown);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(markdown, Does.Not.Contain("[THINK]"), "An answer stored by an older version of AI Studio may still hold the thinking of the model. It leaves without it, as the chat shows it, through the clipboard and every file.");
            Assert.That(markdown, Does.StartWith("The answer."));
        }
    }

    /// <summary>
    /// A text message with the given sources hanging on it.
    /// </summary>
    /// <param name="text">The text the model wrote.</param>
    /// <param name="sources">The sources AI Studio collected for it.</param>
    /// <returns>The content.</returns>
    private static ContentText TextWith(string text, params Source[] sources) => new()
    {
        Text = text,
        Sources = [..sources],
    };

    /// <summary>
    /// Reads the files of a message the way the export menu does.
    /// </summary>
    /// <param name="content">The content to read.</param>
    /// <returns>The files the export menu offers for it.</returns>
    private static IReadOnlyList<MessageFile> FilesOf(IContent content)
    {
        content.TryGetMarkdownText(out var markdown);
        return PlainFileExport.ExtractFiles(MarkdownRenderPlanner.Build(markdown), ',');
    }

    /// <summary>
    /// Names the blocks a Markdown text is made of, headings by their level.
    /// </summary>
    /// <remarks>
    /// Only the blocks of the document itself, not the ones nested in them: whether the source list
    /// stands on the document or inside the last block of the answer is the whole question here.
    /// Markdig hangs a group for link reference definitions at the end of every document, which
    /// carries no text and is left out.
    /// </remarks>
    /// <param name="markdown">The Markdown text to read.</param>
    /// <returns>The names, in the order the blocks stand in.</returns>
    private static IReadOnlyList<string> TopLevelBlocksOf(string markdown) => Markdig.Markdown
        .Parse(markdown, Markdown.SAFE_MARKDOWN_PIPELINE)
        .Where(block => block is not LinkReferenceDefinitionGroup)
        .Select(block => block is HeadingBlock heading ? $"h{heading.Level}" : block.GetType().Name)
        .ToList();

    private static string Lines(params string[] lines) => string.Join('\n', lines);
}