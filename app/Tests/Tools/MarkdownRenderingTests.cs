using System.Net;
using System.Text.RegularExpressions;

using AIStudio.Chat;
using AIStudio.Components;

using Markdig;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;

using MudBlazor;
using MudBlazor.Services;

using Markdown = AIStudio.Tools.Markdown;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks what the window shows of a text: which parts of it reach the reader, and what the window would load.
/// </summary>
/// <remarks>
/// MarkdownPipelineTests look at the parsed document. These tests render it, because MudMarkdown silently leaves out what
/// it does not know. No browser takes part, so what the script makes of a formula stays out of reach here.
/// </remarks>
[TestFixture]
public sealed partial class MarkdownRenderingTests
{
    private const string PIXEL = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    private ServiceProvider services = null!;
    private HtmlRenderer renderer = null!;

    [OneTimeSetUp]
    public void CreateRenderer()
    {
        this.services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime, NoBrowser>()
            .AddSingleton<NavigationManager, NoNavigation>()
            .AddMudServices()
            .AddMudMarkdownServices()
            .BuildServiceProvider();

        this.renderer = new HtmlRenderer(this.services, NullLoggerFactory.Instance);
    }

    [OneTimeTearDown]
    public async Task DisposeRendererAsync()
    {
        await this.renderer.DisposeAsync();
        await this.services.DisposeAsync();
    }

    [TestCase("Questions &amp; answers", "Questions & answers")]
    [TestCase("a &lt; b &gt; c", "a < b > c")]
    [TestCase("&copy; 2026 &ndash; gro&szlig;e &#26085;&#x672C;", "© 2026 – große 日本")]
    [TestCase("**A &amp; B** and [C &amp; D](https://example.org)", "A & B and C & D")]
    [TestCase("| A &amp; B |\n|---|\n| C &amp; D |", "A & BC & D")]
    [TestCase("&lt;script&gt;alert(1)&lt;/script&gt;", "<script>alert(1)</script>")]
    [TestCase("&unknown; stays", "&unknown; stays")]
    public async Task ACharacterWrittenAsAnEntityReachesTheReader(string markdown, string expected)
    {
        var html = await this.RenderAsync(markdown);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(html), Is.EqualTo(expected));
            Assert.That(html, Does.Not.Contain("<script"));
        }
    }

    [TestCase("- [ ] Open\n- [x] Done\n- [X] Done, too", "☐ Open☑ Done☑ Done, too")]
    [TestCase("1. [x] **Done**\n   - [ ] Open", "☑ Done☐ Open")]
    [TestCase("- [ ]", "☐")]
    public async Task ATaskShowsItsBox(string markdown, string expected)
    {
        Assert.That(TextOf(await this.RenderAsync(markdown)), Is.EqualTo(expected));
    }

    [TestCase("- Set a[x] = 1 and b[X] = 2", "Set a[x] = 1 and b[X] = 2")]
    [TestCase("- **[x]** marks a hit", "[x] marks a hit")]
    [TestCase("- [x](https://example.org) is a link", "x is a link")]
    [TestCase("- Item\n\n  [x] in its second paragraph", "Item[x] in its second paragraph")]
    [TestCase("[x] outside of a list", "[x] outside of a list")]
    public async Task ABracketWhichIsNoBoxStaysInTheText(string markdown, string expected)
    {
        Assert.That(TextOf(await this.RenderAsync(markdown)), Is.EqualTo(expected));
    }

    [TestCase("One[^a] and two[^2].\n\n[^2]: Second\n[^a]: First **note**", "One1 and two2.1 First note2 Second", TestName = "{m}(numbered as they come in the text)")]
    [TestCase("Twice[^1] the same[^1].\n\n[^1]: Note", "Twice1 the same1.1 Note", TestName = "{m}(used twice)")]
    [TestCase("Both[^1][^2].\n\n[^1]: A\n[^2]: B", "Both1, 2.1 A2 B", TestName = "{m}(two at the same place)")]
    [TestCase("All[^1][^2][^3].\n\n[^1]: A\n[^2]: B\n[^3]: C", "All1, 2, 3.1 A2 B3 C", TestName = "{m}(three at the same place)")]
    [TestCase("**Bold[^1]**[^2]\n\n[^1]: A\n[^2]: B", "Bold121 A2 B", TestName = "{m}(within bold text)")]
    [TestCase("A [text][^1] and [**more** [x]][^2]\n\n[^1]: A\n[^2]: B", "A [text]1 and [more [x]]21 A2 B", TestName = "{m}(behind brackets)")]
    [TestCase("See [the page[^1]](https://example.org) and [ref][^1]\n\n[^1]: A\n\n[ref]: https://example.org", "See the page1 and [ref]11 A", TestName = "{m}(within and behind a link)")]
    [TestCase("Long[^1].\n\n[^1]: First\n\n    Second[^2]\n[^2]: Inner", "Long1.1 FirstSecond22 Inner", TestName = "{m}(several paragraphs)")]
    [TestCase("List[^1].\n\n[^1]: - a\n    - b", "List1.1ab", TestName = "{m}(starting with a list)")]
    [TestCase("- Item[^1]\n\n| A[^2] |\n|---|\n| B |\n\n[^1]: One\n[^2]: Two", "Item1A2B1 One2 Two", TestName = "{m}(from a list and a table)")]
    [TestCase("Empty[^1].\n\n[^1]:", "Empty1.1", TestName = "{m}(without a text)")]
    public async Task AFootnoteShowsItsNumberAndItsText(string markdown, string expected)
    {
        var html = await this.RenderAsync(markdown);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(html), Is.EqualTo(expected));
            Assert.That(html, Does.Contain("<sup>1</sup>"));
            Assert.That(html, Does.Contain("mud-divider"), "A line separates the notes from the text.");
        }
    }

    /// <summary>
    /// The chat shows the text before and after a formula of its own separately, so a note often stands without its number.
    /// </summary>
    [Test]
    public async Task ANoteWithoutItsNumberStaysInTheText()
    {
        var html = await this.RenderAsync("Text[^3] and[^1].\n\n[^1]: A\n[^2]: Source **B**\n[^3]: C\n[^4]: Source D");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(html), Is.EqualTo("Text1 and2.1 C2 A[^2]: Source B[^4]: Source D"));
            Assert.That(TextOf(await this.RenderAsync("[^1]: Source A")), Is.EqualTo("[^1]: Source A"));
            Assert.That(TextOf(await this.RenderAsync("Text[^1]")), Is.EqualTo("Text[^1]"), "A number without its note stays as well.");
        }
    }

    [TestCase("Text[^1].\n\n[^1]: ![Plan](https://example.org/plan.png) and [more](javascript:alert(1)) &amp; <b>", "Text1.1 Plan (example.org) and more & <b>")]
    [TestCase("[^1]: ![Plan](https://example.org/plan.png) and [more](javascript:alert(1)) &amp; <b>", "[^1]: Plan (example.org) and more & <b>")]
    public async Task ANoteFollowsTheRulesOfAnyOtherText(string markdown, string expected)
    {
        var html = await this.RenderAsync(markdown);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(html), Is.EqualTo(expected));
            Assert.That(Sources().Matches(html), Is.Empty);
            Assert.That(html, Does.Not.Contain("javascript"));
        }
    }

    [TestCase("- Item\n\n  | A | B |\n  |---|---|\n  | 1 | 2 |\n\n  after", "ItemAB12after", "<table", TestName = "{m}(table)")]
    [TestCase("- Item\n  > Quote\n  >\n  > - with a list", "ItemQuotewith a list", "<blockquote>", TestName = "{m}(quote)")]
    [TestCase("1. ## Heading\n   Text", "HeadingText", "mud-typography-h2", TestName = "{m}(heading)")]
    [TestCase("- Item\n\n  ***\n\n  after", "Itemafter", "mud-divider", TestName = "{m}(line)")]
    [TestCase("- a\n  - b\n\n    > c", "abc", "<blockquote>", TestName = "{m}(in a list of its own)")]
    public async Task AListItemShowsEverythingInIt(string markdown, string expected, string expectedElement)
    {
        var html = await this.RenderAsync(markdown);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(html), Is.EqualTo(expected));
            Assert.That(html, Does.Contain(expectedElement));
        }
    }

    [TestCase("| A | B |\n|---|---|", "AB", TestName = "{m}(nothing but a header)")]
    [TestCase("+-----+-----+\n| A   | B   |\n+=====+=====+\n| - a | x   |\n| - b |     |\n+-----+-----+", "ABabx", TestName = "{m}(a list in a cell)")]
    public async Task ATableShowsEverythingInIt(string markdown, string expected)
    {
        Assert.That(TextOf(await this.RenderAsync(markdown)), Is.EqualTo(expected));
    }

    [Test]
    public async Task AListItemFollowsTheRulesOfAnyOtherText()
    {
        var html = await this.RenderAsync("- Item\n\n  | ![Plan](https://example.org/plan.png) |\n  |---|\n  | [more](javascript:alert(1)) |\n\n  > ![Local](/local/file?path=a.png) <script>");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(html), Is.EqualTo("ItemPlan (example.org)moreLocal <script>"));
            Assert.That(Sources().Matches(html), Is.Empty);
            Assert.That(html, Does.Not.Contain("javascript").And.Not.Contain("<script"));
        }
    }

    [TestCase("| A | B |\n|---|---|\n| größe<br>日本 | 3 |\n| 4 | 5 |", "ABgröße日本345", 1, TestName = "{m}(in a cell)")]
    [TestCase("| A<br/>B | C |\n|---|---|\n| **one<BR />two** | [three<br>four](https://example.org) |", "ABConetwothreefour", 3, TestName = "{m}(inside other notations)")]
    [TestCase("A | B\n---|---\n1 | 2<br>\n3 | 4", "AB1234", 1, TestName = "{m}(at the end of a row)")]
    [TestCase("one <br> two<br><br>three", "onetwothree", 3, TestName = "{m}(in a paragraph)")]
    [TestCase("one<br>\ntwo", "onetwo", 1, TestName = "{m}(at the end of a line)")]
    [TestCase("- one<br>two\n- three", "onetwothree", 1, TestName = "{m}(in a list)")]
    [TestCase("Text.\n\n[^1]: one<br>two", "Text.[^1]: onetwo", 1, TestName = "{m}(in a footnote nobody refers to)")]
    public async Task TheTagOfALineBreakIsALineBreak(string markdown, string expected, int expectedLineBreaks)
    {
        foreach (var pipeline in new[] { Markdown.CHAT_MARKDOWN_PIPELINE, Markdown.SAFE_MARKDOWN_PIPELINE, Markdown.CONTENT_MARKDOWN_PIPELINE, Markdown.MAIL_MARKDOWN_PIPELINE })
        {
            var html = await this.RenderAsync(markdown, pipeline);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(TextOf(html).ReplaceLineEndings(string.Empty), Is.EqualTo(expected));
                Assert.That(LineBreaks().Count(html), Is.EqualTo(expectedLineBreaks));
            }
        }
    }

    [TestCase("Write `<br>` here.", "Write <br> here.")]
    [TestCase("a <br onclick=\"alert(1)\"> b <brand> c", "a <br onclick=\"alert(1)\"> b <brand> c")]
    [TestCase(@"a \<br> b", "a <br> b")]
    public async Task AnyOtherTagStaysText(string markdown, string expected)
    {
        var html = await this.RenderAsync(markdown);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(html), Is.EqualTo(expected));
            Assert.That(LineBreaks().Count(html), Is.Zero);
        }
    }

    [TestCase("Set {name=value} here.", TestName = "{m}(a value in braces)")]
    [TestCase("The sets {a, b} and {x}.", TestName = "{m}(a set)")]
    [TestCase("Call f(x){#id .class} here.", TestName = "{m}(attributes)")]
    [TestCase("*[HTML]: Hyper Text\n\nHTML is here.", TestName = "{m}(an abbreviation)")]
    [TestCase("Apple\n:   A fruit\n\nPear\n:   Another one", TestName = "{m}(a list of definitions)")]
    [TestCase(":::info Title\nInside\n:::\nafter", TestName = "{m}(a container)")]
    [TestCase("Before ::inline:: after", TestName = "{m}(a container within a line)")]
    [TestCase("^^^\nInside\n^^^ Caption", TestName = "{m}(a figure)")]
    [TestCase("^^ Below the text", TestName = "{m}(a footer)")]
    [TestCase("x^2 + y^2 = z^2 and H~2~O", TestName = "{m}(raised and lowered characters)")]
    [TestCase("if a ==b== c and i++ + ++j++", TestName = "{m}(marked and inserted text)")]
    [TestCase("He said \"\"well\"\" twice", TestName = "{m}(a citation)")]
    public async Task ARareNotationStaysAsItsAuthorWroteIt(string markdown)
    {
        foreach (var pipeline in new[] { Markdown.CHAT_MARKDOWN_PIPELINE, Markdown.SAFE_MARKDOWN_PIPELINE, Markdown.CONTENT_MARKDOWN_PIPELINE, Markdown.MAIL_MARKDOWN_PIPELINE })
        {
            var html = await this.RenderAsync(markdown, pipeline);

            using (Assert.EnterMultipleScope())
            {
                // The pipelines treat line breaks differently, and only the characters count here:
                Assert.That(WhiteSpace().Replace(TextOf(html), string.Empty), Is.EqualTo(WhiteSpace().Replace(markdown, string.Empty)));
                Assert.That(html, Does.Not.Contain("mud-markdown-error"));
            }
        }
    }

    [TestCase("> [!NOTE]\n> Mind this.", "[!NOTE]Mind this.")]
    [TestCase("# Heading {#anchor}", "Heading {#anchor}")]
    [TestCase("`code`{.cs} and ~~gone~~", "code{.cs} and gone")]
    public async Task ARareNotationStaysNextToAKnownOne(string markdown, string expected)
    {
        Assert.That(TextOf(await this.RenderAsync(markdown)), Is.EqualTo(expected));
    }

    /// <remarks>
    /// An address in the page would let a click with a modifier key, or a script, open the link without the question.
    /// </remarks>
    [Test]
    public async Task ALinkOfAMailShowsItsContentButHasNoAddress()
    {
        var html = await this.RenderAsync($"See [the **offer** 日本](https://example.org/größe), [![Logo]({PIXEL})](https://example.org), ![Plan](https://example.org/plan.png), <info@example.org> and [more](javascript:alert(1)).", Markdown.MAIL_MARKDOWN_PIPELINE);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(WhiteSpace().Replace(TextOf(html), " "), Is.EqualTo("See the offer 日本, , Plan (example.org), info@example.org and more."));
            Assert.That(Sources().Matches(html).Select(match => WebUtility.HtmlDecode(match.Groups[1].Value)), Is.EqualTo(new[] { PIXEL }), "The logo in the link stays.");
            Assert.That(html, Does.Not.Contain("href"));
            Assert.That(Regex.Count(html, "mud-link"), Is.GreaterThanOrEqualTo(4));
        }
    }

    [Test]
    public async Task OnlyAnEmbeddedImageIsRenderedAsAnImage()
    {
        var html = await this.RenderAsync($"![web](https://example.org/a.png) ![local](/local/file?path=a.png) ![embedded]({PIXEL})");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Sources().Matches(html).Select(match => WebUtility.HtmlDecode(match.Groups[1].Value)), Is.EqualTo(new[] { PIXEL }));
            Assert.That(html, Does.Contain("href=\"https://example.org/a.png\""));
            Assert.That(TextOf(html), Is.EqualTo("web (example.org) local"));
        }
    }

    /// <summary>
    /// Checks the lists of InlineFormula: a command which MudMarkdown no longer knows would turn red in the chat.
    /// </summary>
    [Test]
    public async Task MudMarkdownKnowsEveryCommandWhichStaysWithIt()
    {
        var unknown = new List<string>();
        foreach (var command in InlineFormula.COMMANDS.Concat(InlineFormula.TEXT_COMMANDS))
        {
            // Two groups are enough for every command which takes some, and the two sides of a fence belong together:
            var formula = command is "left" or "right" ? @"\left(x\right)" : $@"\{command}{{x}}{{y}}";
            var html = await this.RenderAsync($"The formula ${formula}$ stands here.");
            if (!html.Contains("mud-math", StringComparison.Ordinal) || html.Contains("mud-math-error", StringComparison.Ordinal))
                unknown.Add(command);
        }

        Assert.That(unknown, Is.Empty, "MudMarkdown shows these commands in red. Take them off the lists, so that MathJax typesets them.");
    }

    [TestCase(@"Water is $\ce{H2O}$.", @"\(\ce{H2O}\)", TestName = "{m}(in a sentence)")]
    [TestCase(@"Water is $$\ce{H2O}$$.", @"\[\ce{H2O}\]", TestName = "{m}(between two dollar signs)")]
    [TestCase(@"# About $\ce{H2O}$", @"\(\ce{H2O}\)", TestName = "{m}(in a heading)")]
    [TestCase("| Water |\n|---|\n| $\\ce{H2O}$ |", @"\(\ce{H2O}\)", TestName = "{m}(in a table)")]
    [TestCase(@"- $\ce{H2O}$", @"\(\ce{H2O}\)", TestName = "{m}(in a list)")]
    [TestCase(@"> **$\ce{H2O}$**", @"\(\ce{H2O}\)", TestName = "{m}(in a quote)")]
    public async Task AFormulaWhichOnlyMathJaxCanShowReachesTheScript(string markdown, string expected)
    {
        Assert.That(MathJaxFormulasOf(await this.RenderAsync(markdown)), Is.EqualTo(new[] { expected }));
    }

    [Test]
    public async Task TheSameFormulaMayStandInATextTwice()
    {
        var html = await this.RenderAsync(@"From $\ket{0}$ to $\ket{0}$.");
        Assert.That(MathJaxFormulasOf(html), Is.EqualTo(new[] { @"\(\ket{0}\)", @"\(\ket{0}\)" }));
    }

    [Test]
    public async Task AFormulaBringsNoElementsOfItsOwn()
    {
        var html = await this.RenderAsync(@"$\ce{<img src=x onerror=alert(1)>}$");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(MathJaxFormulasOf(html), Is.EqualTo(new[] { @"\(\ce{<img src=x onerror=alert(1)>}\)" }));
            Assert.That(html, Does.Not.Contain("<img"));
        }
    }

    [Test]
    public async Task MudMarkdownSetsAnyOtherFormulaItself()
    {
        var html = await this.RenderAsync("Energy is $E = mc^2$.");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(MathJaxFormulasOf(html), Is.Empty);
            Assert.That(html, Does.Contain("mud-math"));
        }
    }

    /// <summary>
    /// Only the chat runs the script for formulas, so the source of a formula would stay on the page anywhere else.
    /// </summary>
    [Test]
    public async Task OnlyTheChatHandsAFormulaToTheScript()
    {
        Assert.That(MathJaxFormulasOf(await this.RenderAsync(@"Water is $\ce{H2O}$.", Markdown.SAFE_MARKDOWN_PIPELINE)), Is.Empty);
    }

    /// <summary>
    /// Returns what a reader sees of a rendered text, without anything between its elements.
    /// </summary>
    private static string TextOf(string html) => WebUtility.HtmlDecode(Tags().Replace(html, string.Empty)).Trim();

    private static IEnumerable<string> MathJaxFormulasOf(string html) => MathJaxFormulas().Matches(html).Select(match => WebUtility.HtmlDecode(match.Groups[1].Value));

    private Task<string> RenderAsync(string markdown, MarkdownPipeline? pipeline = null) => this.renderer.Dispatcher.InvokeAsync(async () =>
    {
        var output = await this.renderer.RenderComponentAsync<HighlightedMarkdown>(ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(HighlightedMarkdown.Value)] = markdown,
            [nameof(HighlightedMarkdown.MarkdownPipeline)] = pipeline ?? Markdown.CHAT_MARKDOWN_PIPELINE,
        }));

        return output.ToHtmlString();
    });

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpace();

    [GeneratedRegex(@"<br\b")]
    private static partial Regex LineBreaks();

    [GeneratedRegex("\\ssrc=\"([^\"]*)\"")]
    private static partial Regex Sources();

    [GeneratedRegex("<span class=\"chat-mathjax-inline\">([^<]*)</span>")]
    private static partial Regex MathJaxFormulas();

    /// <summary>
    /// Stands in for the address bar of the browser, which nothing changes here.
    /// </summary>
    private sealed class NoNavigation : NavigationManager
    {
        public NoNavigation() => this.Initialize("http://localhost/", "http://localhost/");
    }

    /// <summary>
    /// Stands in for the browser, which the services of MudBlazor ask for. Rendering alone calls no JavaScript.
    /// </summary>
    private sealed class NoBrowser : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => throw new NotSupportedException("The tests have no browser.");

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => this.InvokeAsync<TValue>(identifier, args);
    }
}