using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

using AIStudio.Tools;

using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

using MudBlazor;

using Markdown = AIStudio.Tools.Markdown;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks that a Markdown text which AI Studio shows loads nothing by itself.
/// </summary>
/// <remarks>
/// A prompt injection could make a model put a part of the chat into the address of an image. Loading the image would hand
/// it to a stranger, without a click. The tests look at the parsed document, since MudMarkdown renders exactly what stands
/// in it: an image as an image, a link as a link.
/// </remarks>
[TestFixture]
public sealed partial class MarkdownPipelineTests
{
    private const string PIXEL = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    private static readonly TestCaseData<MarkdownPipeline>[] DISPLAY_PIPELINES =
    [
        new(Markdown.SAFE_MARKDOWN_PIPELINE) { TestName = "{m}(safe)" },
        new(Markdown.CHAT_MARKDOWN_PIPELINE) { TestName = "{m}(chat)" },
        new(Markdown.CONTENT_MARKDOWN_PIPELINE) { TestName = "{m}(content)" },
    ];

    [TestCaseSource(nameof(DISPLAY_PIPELINES))]
    public void AnImageFromTheWebBecomesALink(MarkdownPipeline pipeline)
    {
        var link = Markdig.Markdown.Parse("Before ![Größe 日本](https://example.org/a.png?q=1 \"Title\") after", pipeline).Descendants<LinkInline>().Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(link.IsImage, Is.False);
            Assert.That(link.Url, Is.EqualTo("https://example.org/a.png?q=1"));
            Assert.That(PlainFileExport.ToPlainText(link), Is.EqualTo("Größe 日本"));
        }
    }

    [TestCaseSource(nameof(DISPLAY_PIPELINES))]
    public void AnImageOfEveryPartOfATextBecomesALink(MarkdownPipeline pipeline)
    {
        var text = Lines(
            "# Heading ![a](https://example.org/1.png)",
            string.Empty,
            "| Column ![b](https://example.org/2.png) |",
            "|---|",
            "| **bold ![c](https://example.org/3.png)** |",
            string.Empty,
            "- Item ![d][reference]",
            string.Empty,
            "> Quote ![e](HTTP://example.org/5.png)",
            string.Empty,
            "Note[^1]",
            string.Empty,
            "[^1]: Footnote ![f](https://example.org/6.png)",
            string.Empty,
            "[reference]: https://example.org/4.png");

        var links = Markdig.Markdown.Parse(text, pipeline).Descendants<LinkInline>().ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(links.Where(link => link.IsImage), Is.Empty);
            Assert.That(links.Select(PlainFileExport.ToPlainText), Is.EquivalentTo(new[] { "a", "b", "c", "d", "e", "f" }));
        }
    }

    [TestCaseSource(nameof(DISPLAY_PIPELINES))]
    public void AnEmbeddedImageStaysAnImage(MarkdownPipeline pipeline)
    {
        // AI Studio shows the pages of a document like this:
        var images = Markdig.Markdown.Parse(Lines($"![Image]({PIXEL})", string.Empty, $"[![Logo]({PIXEL})](https://example.org)"), pipeline).Descendants<LinkInline>().Where(link => link.IsImage).ToList();

        Assert.That(images.Select(image => image.Url), Is.EqualTo(new[] { PIXEL, PIXEL }));
    }

    [Test]
    public void AnImageWithoutADescriptionShowsItsAddress()
    {
        var link = Parse("![](https://example.org/a.png)").Descendants<LinkInline>().Single();

        Assert.That(PlainFileExport.ToPlainText(link), Is.EqualTo("https://example.org/a.png"));
    }

    [TestCase("![Plan](plan.png)", "Plan")]
    [TestCase("![](plan.png)", "plan.png")]
    [TestCase("![Plan](/local/file?path=%2Fplan.png)", "Plan")]
    [TestCase("![Plan](//example.org/plan.png)", "Plan")]
    [TestCase("![Plan](file:///home/user/plan.png)", "Plan")]
    [TestCase("![Plan](blob:https://example.org/1)", "Plan")]
    [TestCase("![Plan](data:text/html;base64,PGI+)", "Plan")]
    [TestCase("![](data:text/html;base64,PGI+)", "")]
    [TestCase("Before ![A **bold** plan](plan.png) and ![more](more.png) after", "Before A bold plan and more after")]
    [TestCase("![Plan](&#9;data:image/png;base64,PGI+)", "Plan")]
    public void AnyOtherImageBecomesText(string text, string expected)
    {
        var document = Parse(text);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(document.Descendants<LinkInline>(), Is.Empty);
            Assert.That(PlainFileExport.ToPlainText(document), Is.EqualTo(expected));
        }
    }

    [Test]
    public void AnImageInsideALinkBecomesTheTextOfTheLink()
    {
        var link = Parse("[![Logo](https://example.org/logo.png)](https://example.org/page)").Descendants<LinkInline>().Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(link.Url, Is.EqualTo("https://example.org/page"));
            Assert.That(PlainFileExport.ToPlainText(link), Is.EqualTo("Logo"));
        }
    }

    [Test]
    public void ALinkInTheDescriptionOfAnImageBecomesText()
    {
        var link = Parse("![A [chart](https://example.org/page) and ![more](https://example.org/b.png)](https://example.org/a.png)").Descendants<LinkInline>().Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(link.Url, Is.EqualTo("https://example.org/a.png"));
            Assert.That(PlainFileExport.ToPlainText(link), Is.EqualTo("A chart and more"));
        }
    }

    [Test]
    public void AnImageInsideCodeStaysCode()
    {
        var document = Parse(Lines("`![a](https://example.org/a.png)`", string.Empty, "```markdown", "![b](https://example.org/b.png)", "```"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(document.Descendants<CodeInline>().Single().Content, Is.EqualTo("![a](https://example.org/a.png)"));
            Assert.That(document.Descendants<FencedCodeBlock>().Single().Lines.ToString(), Is.EqualTo("![b](https://example.org/b.png)"));
        }
    }

    [Test]
    public void ReadingATextLeavesItsImagesAlone()
    {
        var image = Markdig.Markdown.Parse("![Plan](https://example.org/plan.png)", Markdown.READING_MARKDOWN_PIPELINE).Descendants<LinkInline>().Single();

        Assert.That(image.IsImage, Is.True, "The code which only reads a text decides about its images itself.");
    }

    /// <summary>
    /// Checks that every component which shows Markdown names a pipeline which keeps the text from loading images.
    /// </summary>
    /// <remarks>
    /// Without a pipeline, MudMarkdown takes one of its own, which allows images and HTML.
    /// </remarks>
    [Test]
    public void EveryTextIsShownWithAPipelineForShowing()
    {
        var components = typeof(Markdown).Assembly.GetTypes().Where(type => type.IsSubclassOf(typeof(MudMarkdown))).Append(typeof(MudMarkdown)).Select(type => type.Name).ToHashSet();
        var files = Directory.EnumerateFiles(AppSourceDirectory(), "*.*", SearchOption.AllDirectories)
            .Where(path => Path.GetExtension(path) is ".razor" or ".cs" && !IsBuildOutput(path))
            .Select(path => (Name: Path.GetFileName(path), Text: File.ReadAllText(path)))
            .ToList();

        var tags = files.SelectMany(file => Tag().Matches(file.Text).Where(tag => components.Contains(tag.Groups["name"].Value)).Select(tag => $"{file.Name}: {tag.Value}")).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tags, Has.Count.GreaterThan(15), "The test found too few components which show Markdown.");
            Assert.That(tags.Where(tag => !DisplayPipeline().IsMatch(tag)), Is.Empty);
            Assert.That(files.Where(file => components.Any(component => file.Text.Contains($"OpenComponent<{component}>"))).Select(file => file.Name), Is.Empty, "This test only reads the tags of components.");
        }
    }

    [GeneratedRegex(@"<(?<name>[A-Z]\w*)\s[^>]*>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"MarkdownPipeline=""@?Markdown\.(SAFE|CHAT|CONTENT)_MARKDOWN_PIPELINE""")]
    private static partial Regex DisplayPipeline();

    private static MarkdownDocument Parse(string text) => Markdig.Markdown.Parse(text, Markdown.CHAT_MARKDOWN_PIPELINE);

    private static string Lines(params string[] lines) => string.Join('\n', lines);

    private static bool IsBuildOutput(string path) => Path.GetRelativePath(AppSourceDirectory(), path).Split(Path.DirectorySeparatorChar)[0] is "bin" or "obj";

    private static string AppSourceDirectory([CallerFilePath] string sourceFilePath = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourceFilePath)!, "..", "..", "MindWork AI Studio"));
}