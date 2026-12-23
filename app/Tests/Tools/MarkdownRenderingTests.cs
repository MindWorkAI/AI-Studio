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
    [TestCase(@"# About $\hslash$", @"\(\hslash\)", TestName = "{m}(in a heading)")]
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