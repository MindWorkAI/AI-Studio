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
/// Checks that a Markdown text which AI Studio shows loads nothing by itself, and that its links lead only out of the app.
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
            Assert.That(PlainFileExport.ToPlainText(link), Is.EqualTo("Größe 日本 (example.org)"));
        }
    }

    [TestCase("https://example.org", "example.org")]
    [TestCase("HTTPS://Example.ORG:8080/a.png", "example.org")]
    [TestCase("https://known.example@example.org/a.png", "example.org")]
    [TestCase("https://known.example:443@example.org/a.png", "example.org")]
    [TestCase("https://exam&#9;ple.org/a.png", "example.org")]
    [TestCase("https://größe.example/日本.png", "xn--gre-6ka8i.example")]
    [TestCase("https://gro\u0308ße.example/a.png", "xn--gre-6ka8i.example")]
    [TestCase("https://b\u0430nk.example/a.png", "xn--bnk-6cd.example")]
    [TestCase("https://192.0.2.1/a.png", "192.0.2.1")]
    [TestCase("https://[2001:db8::1]:443/a.png", "2001:db8::1")]
    public void ALinkToAnImageNamesTheServerOfTheImage(string address, string expected)
    {
        var link = Parse($"![Plan]({address})").Descendants<LinkInline>().Single();

        Assert.That(PlainFileExport.ToPlainText(link), Is.EqualTo($"Plan ({expected})"));
    }

    [TestCase("https://")]
    [TestCase("https:///example.org/a.png")]
    [TestCase("https://exa%20mple.org/a.png")]
    [TestCase("https://example.org&#92;@known.example/a.png")]
    [TestCase("https://&#xAD;/a.png")]
    [TestCase("https://_\u0430/a.png")]
    public void AnImageWhoseServerNobodyCanTellBecomesItsDescription(string address)
    {
        var document = Parse($"![Plan]({address})");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(document.Descendants<LinkInline>(), Is.Empty);
            Assert.That(PlainFileExport.ToPlainText(document), Is.EqualTo("Plan"));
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
            Assert.That(links.Select(PlainFileExport.ToPlainText), Is.EquivalentTo(new[] { "a (example.org)", "b (example.org)", "c (example.org)", "d (example.org)", "e (example.org)", "f (example.org)" }));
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
            Assert.That(PlainFileExport.ToPlainText(link), Is.EqualTo("A chart and more (example.org)"));
        }
    }

    [TestCaseSource(nameof(DISPLAY_PIPELINES))]
    public void ALinkToTheWebAMailAddressOrAPhoneNumberStaysALink(MarkdownPipeline pipeline)
    {
        string[] addresses = ["https://example.org/größe?q=日本#part", "HTTP://example.org", "mailto:info@example.org", "tel:+49123456", "#heading"];
        var links = Markdig.Markdown.Parse(string.Join(' ', addresses.Select(address => $"[text]({address})")), pipeline).Descendants<LinkInline>();

        Assert.That(links.Select(link => link.Url), Is.EqualTo(addresses));
    }

    [TestCaseSource(nameof(DISPLAY_PIPELINES))]
    public void AnyOtherLinkBecomesItsText(MarkdownPipeline pipeline)
    {
        string[] addresses =
        [
            "javascript:alert(1)",
            "JavaScript:alert(1)",
            "java&#9;script:alert(1)",
            "java&#10;script:alert(1)",
            "&#1;javascript:alert(1)",
            "vbscript:x",
            "data:text/html,x",
            "blob:https://example.org/1",
            "file:///etc/hosts",
            "ftp://example.org/a",
            "ms-settings:about",
            "/local/file?path=%2Fetc%2Fhosts",
            "local/file?path=x",
            "?path=x",
            "//example.org/a",
            "www.example.org",
        ];

        using (Assert.EnterMultipleScope())
            foreach (var address in addresses)
            {
                var document = Markdig.Markdown.Parse($"Before [the **bold** text]({address}) after", pipeline);

                Assert.That(document.Descendants<LinkInline>(), Is.Empty, address);
                Assert.That(PlainFileExport.ToPlainText(document), Is.EqualTo("Before the bold text after"), address);
            }
    }

    [Test]
    public void ALinkWithAReferenceFollowsTheSameRule()
    {
        var document = Parse(Lines("[good] and [bad]", string.Empty, "[good]: https://example.org", "[bad]: javascript:alert(1)"));

        Assert.That(document.Descendants<LinkInline>().Select(link => link.Url), Is.EqualTo(new[] { "https://example.org" }));
    }

    [TestCase("<https://example.org/a?b=1>", "https://example.org/a?b=1", "https://example.org/a?b=1")]
    [TestCase("<info@example.org>", "mailto:info@example.org", "info@example.org")]
    [TestCase("https://example.org/a", "https://example.org/a", "https://example.org/a")]
    [TestCase("www.example.org", "http://www.example.org", "www.example.org")]
    public void AnAddressWithoutATextIsShownAsALink(string text, string expectedAddress, string expectedText)
    {
        var document = Parse($"See {text} for more.");
        var link = document.Descendants<LinkInline>().Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(link.Url, Is.EqualTo(expectedAddress));
            Assert.That(PlainFileExport.ToPlainText(link), Is.EqualTo(expectedText));
            Assert.That(document.Descendants<AutolinkInline>(), Is.Empty, "MudMarkdown shows nothing for an address between angle brackets.");
            Assert.That(PlainFileExport.ToPlainText(document), Is.EqualTo($"See {expectedText} for more."));
        }
    }

    [Test]
    public void AnAddressBetweenAngleBracketsFollowsTheRuleOfLinks()
    {
        var document = Parse("See <javascript:alert(1)> here.");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(document.Descendants<LinkInline>(), Is.Empty);
            Assert.That(PlainFileExport.ToPlainText(document), Is.EqualTo("See javascript:alert(1) here."));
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
    public void ReadingATextLeavesItsImagesAndLinksAlone()
    {
        var links = Markdig.Markdown.Parse("![Plan](https://example.org/plan.png) [Report](file:///home/user/report.pdf)", Markdown.READING_MARKDOWN_PIPELINE).Descendants<LinkInline>().ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(links.Select(link => link.IsImage), Is.EqualTo(new[] { true, false }), "The code which only reads a text decides about its images itself.");
            Assert.That(links[1].Url, Is.EqualTo("file:///home/user/report.pdf"), "A document keeps the links to the local sources of an answer.");
        }
    }

    /// <summary>
    /// Checks that every component which shows Markdown names a pipeline which keeps the text from loading images, and that
    /// none of them uses MudMarkdown itself.
    /// </summary>
    /// <remarks>
    /// Without a pipeline, MudMarkdown takes one of its own, which allows images and HTML. HighlightedMarkdown and what
    /// derives from it show the parts of a text which MudMarkdown leaves out.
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
            Assert.That(tags.Where(tag => tag.Contains($"<{nameof(MudMarkdown)} ")), Is.Empty, "Use HighlightedMarkdown, which shows more parts of a text than MudMarkdown does.");
            Assert.That(files.Where(file => components.Any(component => file.Text.Contains($"OpenComponent<{component}>"))).Select(file => file.Name), Is.Empty, "This test only reads the tags of components.");
        }
    }

    [GeneratedRegex(@"<(?<name>[A-Z]\w*)\s[^>]*>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"MarkdownPipeline=""@?Markdown\.(SAFE|CHAT|CONTENT|MAIL)_MARKDOWN_PIPELINE""")]
    private static partial Regex DisplayPipeline();

    private static MarkdownDocument Parse(string text) => Markdig.Markdown.Parse(text, Markdown.CHAT_MARKDOWN_PIPELINE);

    private static string Lines(params string[] lines) => string.Join('\n', lines);

    private static bool IsBuildOutput(string path) => Path.GetRelativePath(AppSourceDirectory(), path).Split(Path.DirectorySeparatorChar)[0] is "bin" or "obj";

    private static string AppSourceDirectory([CallerFilePath] string sourceFilePath = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourceFilePath)!, "..", "..", "MindWork AI Studio"));
}