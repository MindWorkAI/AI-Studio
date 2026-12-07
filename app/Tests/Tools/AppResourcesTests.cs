using System.Reflection;
using System.Text;

using AIStudio.Tools;
using AIStudio.TrimSmokeTest;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks how AI Studio reads the files which come with it.
/// </summary>
/// <remarks>
/// The tests run a development build, which reads the files from its output folder: the project file copies every
/// embedded file there as well. A release reads them from the files embedded into the app instead, which every build
/// carries, so the tests check those through AppResources.EmbeddedFiles.
/// </remarks>
[TestFixture]
public sealed class AppResourcesTests
{
    [Test]
    public async Task AFileOfTheAppIsRead()
    {
        var text = await AppResources.ReadTextAsync("Assistants/PromptOptimizer/prompting_guideline.md");

        Assert.That(text, Is.Not.Empty);
    }

    [Test]
    public async Task BackslashesAndOuterSlashesAreAccepted()
    {
        var withSlashes = await AppResources.ReadTextAsync("Assistants/PromptOptimizer/prompting_guideline.md");
        var withBackslashes = await AppResources.ReadTextAsync("/Assistants\\PromptOptimizer\\prompting_guideline.md");

        Assert.That(withBackslashes, Is.EqualTo(withSlashes));
    }

    [Test]
    public async Task AMissingFileGivesAnEmptyText()
    {
        var text = await AppResources.ReadTextAsync("Assistants/PromptOptimizer/does-not-exist.md");

        Assert.That(text, Is.Empty);
    }

    [Test]
    public void AFolderOfTheAppListsItsFiles()
    {
        var provider = AppResources.FolderProvider("Assistants/PromptOptimizer");

        Assert.That(provider.GetDirectoryContents(string.Empty).Select(file => file.Name), Does.Contain("prompting_guideline.md"));
    }

    [Test]
    public void TheReleaseCanOpenEveryEmbeddedFile()
    {
        var embeddedFiles = AppResources.EmbeddedFiles();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(EmbeddedFileWalker.FindAll(embeddedFiles), Is.Not.Empty, "The app embeds no files at all, so nothing got checked.");
            Assert.That(EmbeddedFileWalker.FindUnreadable(embeddedFiles), Is.Empty, "The manifest names these files, but the app does not carry them, so a release cannot read them. A name which ends like a culture, e.g., 'values.de.json', moves a file into a satellite assembly.");
        }
    }

    [Test]
    public async Task AFileTheManifestNamesButTheAssemblyLacksGivesAnEmptyText()
    {
        var assembly = new ManifestOnlyAssembly();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await AppResources.ReadEmbeddedTextAsync(assembly, "Folder/present.md"), Is.EqualTo(ManifestOnlyAssembly.PRESENT_TEXT));
            Assert.That(await AppResources.ReadEmbeddedTextAsync(assembly, "Folder/missing.json"), Is.Empty);
        }
    }

    /// <summary>
    /// An assembly whose manifest names two files, but which carries only one of them, as the app did when the build
    /// had moved a file into a satellite assembly.
    /// </summary>
    private sealed class ManifestOnlyAssembly : Assembly
    {
        public const string PRESENT_TEXT = "The file which the assembly carries.";

        private const string MANIFEST_NAME = "Microsoft.Extensions.FileProviders.Embedded.Manifest.xml";

        private const string PRESENT_RESOURCE = "Fake.Folder.present.md";

        private const string MANIFEST =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <Manifest>
              <ManifestVersion>1.0</ManifestVersion>
              <FileSystem>
                <Directory Name="Folder">
                  <File Name="present.md"><ResourcePath>Fake.Folder.present.md</ResourcePath></File>
                  <File Name="missing.json"><ResourcePath>Fake.Folder.missing.json</ResourcePath></File>
                </Directory>
              </FileSystem>
            </Manifest>
            """;

        public override string Location => string.Empty;

        public override string[] GetManifestResourceNames() => [MANIFEST_NAME, PRESENT_RESOURCE];

        public override Stream? GetManifestResourceStream(string name) => name switch
        {
            MANIFEST_NAME => new MemoryStream(Encoding.UTF8.GetBytes(MANIFEST)),
            PRESENT_RESOURCE => new MemoryStream(Encoding.UTF8.GetBytes(PRESENT_TEXT)),
            _ => null
        };
    }
}