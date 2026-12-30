using AIStudio.Components;
using AIStudio.Tools;

using static AIStudio.Tests.Components.AppComponentRenderer;

namespace AIStudio.Tests.Components;

/// <summary>
/// Checks how the information page shows where the log files and the data folders lie.
/// </summary>
[TestFixture]
public sealed class PathLocationTests
{
    private string folder = string.Empty;
    private AppComponentRenderer renderer = null!;

    [OneTimeSetUp]
    public void CreateRenderer()
    {
        this.renderer = new();
        this.folder = Directory.CreateTempSubdirectory("ai-studio-path-location-").FullName;
    }

    [OneTimeTearDown]
    public async Task DisposeRendererAsync()
    {
        await this.renderer.DisposeAsync();
        Directory.Delete(this.folder, true);
    }

    [Test]
    public async Task ALogFileShowsItsPathAndOneButton()
    {
        var path = Path.Combine(this.folder, "Übersicht 日本.log");
        await File.WriteAllTextAsync(path, "-");

        await this.AssertLocationAsync(path);
    }

    [Test]
    public async Task ADataFolderShowsItsPathAndOneButton() => await this.AssertLocationAsync(this.folder);

    /// <summary>
    /// The paths arrive from the runtime after the page rendered once.
    /// </summary>
    [Test]
    public async Task APathWhichIsNotKnownYetOffersNothing()
    {
        var html = await this.RenderAsync(string.Empty);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(html), Does.Contain("Usage log file"));
            Assert.That(ShowsIcon(html, AppIcons.FOLDER_OPEN), Is.False);
            Assert.That(ShowsIcon(html, AppIcons.WARNING), Is.False, "Nothing is missing as long as nobody knows the path.");
        }
    }

    /// <summary>
    /// The path itself copies on a click, so there is no second button for that.
    /// </summary>
    private async Task AssertLocationAsync(string path)
    {
        var html = await this.RenderAsync(path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(html), Does.Contain("Usage log file").And.Contain(path));
            Assert.That(html, Does.Contain("mud-link"));
            Assert.That(ShowsIcon(html, AppIcons.FOLDER_OPEN), Is.True);
            Assert.That(ShowsIcon(html, AppIcons.COPY), Is.False);
            Assert.That(ShowsIcon(html, AppIcons.OPEN_EXTERNAL), Is.False);
        }
    }

    private Task<string> RenderAsync(string path) => this.renderer.RenderAsync<PathLocation>(new()
    {
        [nameof(PathLocation.Title)] = "Usage log file",
        [nameof(PathLocation.Path)] = path,
    });
}