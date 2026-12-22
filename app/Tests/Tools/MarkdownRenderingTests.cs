using System.Net;
using System.Text.RegularExpressions;

using AIStudio.Tools;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;

using MudBlazor;
using MudBlazor.Services;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks what MudMarkdown makes of a text: which parts of it reach the reader, and what the window would load.
/// </summary>
/// <remarks>
/// MarkdownPipelineTests look at the parsed document. These tests render it, because MudMarkdown silently leaves out what
/// it does not know. No browser takes part, so formulas and diagrams stay out of reach here.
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
            Assert.That(WebUtility.HtmlDecode(Tags().Replace(html, string.Empty)).Trim(), Is.EqualTo(expected));
            Assert.That(html, Does.Not.Contain("<script"));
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
            Assert.That(WebUtility.HtmlDecode(Tags().Replace(html, string.Empty)).Trim(), Is.EqualTo("web (example.org) local"));
        }
    }

    private Task<string> RenderAsync(string markdown) => this.renderer.Dispatcher.InvokeAsync(async () =>
    {
        var output = await this.renderer.RenderComponentAsync<MudMarkdown>(ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(MudMarkdown.Value)] = markdown,
            [nameof(MudMarkdown.MarkdownPipeline)] = Markdown.CHAT_MARKDOWN_PIPELINE,
        }));

        return output.ToHtmlString();
    });

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tags();

    [GeneratedRegex("\\ssrc=\"([^\"]*)\"")]
    private static partial Regex Sources();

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