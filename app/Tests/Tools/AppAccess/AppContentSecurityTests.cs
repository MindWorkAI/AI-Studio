using System.Net;

using AIStudio.Tools.Security;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AIStudio.Tests.Tools.AppAccess;

/// <summary>
/// Checks that whatever the app server sends keeps the window from loading images from the internet.
/// </summary>
/// <remarks>
/// The answers come from a real server with a real Blazor page, since Blazor adds a policy of its own to the same header.
/// </remarks>
[TestFixture]
public sealed class AppContentSecurityTests
{
    private const string STRICTER_POLICY = "default-src 'none'; img-src data:";

    private WebApplication app = null!;
    private HttpClient client = null!;
    private string imagePath = null!;

    [OneTimeSetUp]
    public async Task StartServerAsync()
    {
        this.imagePath = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"{Guid.NewGuid():N}.png");
        await File.WriteAllBytesAsync(this.imagePath, [0x89, 0x50, 0x4E, 0x47]);

        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddRazorComponents().AddInteractiveServerComponents();

        this.app = builder.Build();
        this.app.UseMiddleware<AppContentSecurityMiddleware>();
        this.app.Use(FileHandler.HandlerAsync);
        this.app.UseAntiforgery();
        this.app.MapGet("/stricter", (HttpContext context) =>
        {
            context.Response.Headers.ContentSecurityPolicy = STRICTER_POLICY;
            return Results.Text("<html></html>", "text/html");
        });

        this.app.MapRazorComponents<TestPage>().AddInteractiveServerRenderMode();
        await this.app.StartAsync();
        this.client = new HttpClient { BaseAddress = new Uri(this.app.Urls.Single()) };
    }

    [OneTimeTearDown]
    public async Task StopServerAsync()
    {
        this.client.Dispose();
        await this.app.DisposeAsync();
        File.Delete(this.imagePath);
    }

    [Test]
    public async Task APageOfBlazorCarriesThePolicyNextToTheOneOfBlazor()
    {
        using var response = await this.client.GetAsync("/content-security-test");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain(TestPage.TEXT));
            Assert.That(PoliciesOf(response), Is.EquivalentTo(new[] { "frame-ancestors 'self'", AppContentSecurityMiddleware.IMAGE_POLICY }));
            Assert.That(response.Headers.GetValues(AppContentSecurityMiddleware.DNS_PREFETCH_HEADER), Is.EqualTo(new[] { "off" }));
        }
    }

    [Test]
    public async Task AStricterPolicyOfAnEndpointStays()
    {
        using var response = await this.client.GetAsync("/stricter");

        Assert.That(PoliciesOf(response), Is.EquivalentTo(new[] { STRICTER_POLICY, AppContentSecurityMiddleware.IMAGE_POLICY }));
    }

    [Test]
    public async Task ALocalFileRunsNoScripts()
    {
        using var response = await this.client.GetAsync(FileHandler.CreateFileUrl(this.imagePath));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("image/png"));
            Assert.That(PoliciesOf(response), Is.EquivalentTo(new[] { "sandbox", AppContentSecurityMiddleware.IMAGE_POLICY }));
        }
    }

    [TestCase("größe ß € é ø ş ł ж 日本 한.png")]
    [TestCase("gro\u0308ße.png")]
    [TestCase("100% & 'more'.png")]
    public async Task ALocalFileArrivesWhateverItsNameContains(string fileName)
    {
        var directory = Directory.CreateDirectory(Path.Combine(TestContext.CurrentContext.WorkDirectory, $"{Guid.NewGuid():N}"));
        try
        {
            var path = Path.Combine(directory.FullName, fileName);
            await File.WriteAllBytesAsync(path, [0x89, 0x50, 0x4E, 0x47]);
            using var response = await this.client.GetAsync(FileHandler.CreateFileUrl(path));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(await response.Content.ReadAsByteArrayAsync(), Has.Length.EqualTo(4));
                Assert.That(response.Content.Headers.ContentDisposition?.FileNameStar, Is.EqualTo(fileName));
            }
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Test]
    public async Task AnAnswerWithoutContentCarriesThePolicyAsWell()
    {
        using var response = await this.client.GetAsync("/does-not-exist");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(PoliciesOf(response), Does.Contain(AppContentSecurityMiddleware.IMAGE_POLICY));
        }
    }

    private static string[] PoliciesOf(HttpResponseMessage response) => response.Headers.TryGetValues("Content-Security-Policy", out var policies) ? policies.ToArray() : [];

    /// <summary>
    /// The page the test server shows. Blazor finds only the public pages of an assembly.
    /// </summary>
    [Route("/content-security-test")]
    public sealed class TestPage : ComponentBase
    {
        public const string TEXT = "A page of the test";

        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, TEXT);
    }
}