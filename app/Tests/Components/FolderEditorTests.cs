using AIStudio.Components;

using static AIStudio.Tests.Components.AppComponentRenderer;

namespace AIStudio.Tests.Components;

/// <summary>
/// Checks what the editor for a single folder shows.
/// </summary>
[TestFixture]
public sealed class FolderEditorTests
{
    private readonly string defaultFolder = Path.Combine(Path.GetTempPath(), "AI Studio");
    private AppComponentRenderer renderer = null!;

    [OneTimeSetUp]
    public void CreateRenderer() => this.renderer = new();

    [OneTimeTearDown]
    public async Task DisposeRendererAsync() => await this.renderer.DisposeAsync();

    [Test]
    public async Task AnUnsetFolderShowsItsDefault()
    {
        var text = await this.RenderAsync(string.Empty, this.defaultFolder);

        Assert.That(text, Does.Contain(this.defaultFolder).And.Contain("This is the default.").And.Not.Contain("Restore default"));
    }

    [Test]
    public async Task WithoutADefaultNoFolderIsChosen()
    {
        var text = await this.RenderAsync(string.Empty, string.Empty);

        Assert.That(text, Does.Contain("No folder is chosen.").And.Contain("Choose folder").And.Not.Contain("Remove folder"));
    }

    [Test]
    public async Task AChosenFolderLeadsBackToTheDefaultOrToNone()
    {
        var folder = Path.Combine(Path.GetTempPath(), "Ablage ä ß 日本");

        var withDefault = await this.RenderAsync(folder, this.defaultFolder);
        var withoutDefault = await this.RenderAsync(folder, string.Empty);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withDefault, Does.Contain(folder).And.Contain("Restore default").And.Not.Contain("This is the default."));
            Assert.That(withoutDefault, Does.Contain(folder).And.Contain("Remove folder"));
        }
    }

    [Test]
    public async Task AFolderOfAnotherSystemSaysThatItIsNoneHere()
    {
        var foreignFolder = OperatingSystem.IsWindows() ? "/srv/ablage" : @"C:\Ablage";

        var html = await this.RenderHtmlAsync(foreignFolder, string.Empty);

        Assert.That(html, Does.Contain("mud-warning-text"), "An organization may name one folder for all of its computers.");
    }

    private async Task<string> RenderAsync(string text, string folderOfTheDefault) => TextOf(await this.RenderHtmlAsync(text, folderOfTheDefault));

    private Task<string> RenderHtmlAsync(string text, string folderOfTheDefault) => this.renderer.RenderAsync<FolderEditor>(new()
    {
        [nameof(FolderEditor.Text)] = text,
        [nameof(FolderEditor.Label)] = "Folder for New Files",
        [nameof(FolderEditor.DefaultFolder)] = folderOfTheDefault,
    });
}