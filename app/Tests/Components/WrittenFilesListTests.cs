using AIStudio.Components;
using AIStudio.Tools.FileWriting;

using static AIStudio.Tests.Components.AppComponentRenderer;

namespace AIStudio.Tests.Components;

/// <summary>
/// Checks what the window offers for the files the AI wrote.
/// </summary>
[TestFixture]
public sealed class WrittenFilesListTests
{
    private string folder = string.Empty;
    private AppComponentRenderer renderer = null!;

    [OneTimeSetUp]
    public void CreateRenderer()
    {
        this.renderer = new();
        this.folder = Directory.CreateTempSubdirectory("ai-studio-written-files-").FullName;
    }

    [OneTimeTearDown]
    public async Task DisposeRendererAsync()
    {
        await this.renderer.DisposeAsync();
        Directory.Delete(this.folder, true);
    }

    [Test]
    public async Task AFileOpensFromItsPathAndShowsItsSize()
    {
        var html = await this.RenderAsync(this.CreateFile("Übersicht 日本.md"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(html), Does.Contain("Files the AI wrote").And.Contain("Übersicht 日本.md").And.Contain("2 kB"));
            Assert.That(html, Does.Contain("mud-link"));
        }
    }

    [Test]
    public async Task AFileWhichTheSystemWouldRunIsNoLink()
    {
        var html = await this.RenderAsync(this.CreateFile("Start.command"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(html), Does.Contain("Start.command"));
            Assert.That(html, Does.Not.Contain("mud-link"), "A click on what an AI wrote never runs anything.");
        }
    }

    [Test]
    public async Task AFileWhichIsGoneIsNoLink()
    {
        var html = await this.RenderAsync(Path.Combine(this.folder, "Verschoben.md"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(html), Does.Contain("Verschoben.md"));
            Assert.That(html, Does.Not.Contain("mud-link"));
        }
    }

    private Task<string> RenderAsync(string path) => this.renderer.RenderAsync<WrittenFilesList>(new()
    {
        [nameof(WrittenFilesList.Files)] = new[] { new WrittenFile { Path = path, SizeBytes = 2_048 } },
    });

    private string CreateFile(string name)
    {
        var path = Path.Combine(this.folder, name);
        File.WriteAllText(path, "-");
        return path;
    }
}