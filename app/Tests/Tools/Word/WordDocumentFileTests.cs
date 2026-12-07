using System.Globalization;

using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools.OpenXml;
using AIStudio.Tools.DocumentSegments;
using AIStudio.Tools.OpenXml;
using AIStudio.Tools.Word;

using DocumentFormat.OpenXml.Packaging;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Word;

/// <summary>
/// Checks that a document comes about without anything next to the file the user chose, and
/// without touching the template.
/// </summary>
/// <remarks>
/// Inside the Flatpak, the save dialog grants access to exactly the chosen file. A temporary file next
/// to it, or a file moved there, fails, which no test on another system would notice otherwise.
/// </remarks>
[TestFixture]
public sealed class WordDocumentFileTests
{
    private const string MARKDOWN = "# Mars\n\nClose to Earth.";

    private static readonly byte[] PREVIOUS_CONTENT = [1, 2, 3];

    private string templateFolder = string.Empty;
    private string targetFolder = string.Empty;

    [SetUp]
    public void CreateFolders()
    {
        var testFolder = Path.Join(Path.GetTempPath(), "mindwork-ai-studio-tests", Guid.NewGuid().ToString("N"));
        this.templateFolder = Directory.CreateDirectory(Path.Join(testFolder, "templates")).FullName;
        this.targetFolder = Directory.CreateDirectory(Path.Join(testFolder, "documents")).FullName;
    }

    [TearDown]
    public void RemoveFolders() => Directory.Delete(Path.GetDirectoryName(this.templateFolder)!, true);

    [Test]
    public async Task TheDocumentGoesIntoTheChosenFileOnly()
    {
        var templatePath = await this.CreateTemplateAsync();
        var templateContent = await File.ReadAllBytesAsync(templatePath);
        var targetPath = Path.Join(this.targetFolder, "Mars.docx");
        await File.WriteAllBytesAsync(targetPath, PREVIOUS_CONTENT);
        var stagedFiles = StagingFolder.Files();

        var isWritten = await WordDocumentFile.CreateAsync(templatePath, targetPath, MARKDOWN, WordHeadingLevels.AS_THEY_ARE, NullLogger.Instance, CancellationToken.None);

        using var document = WordprocessingDocument.Open(targetPath, false);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(isWritten, Is.True);
            Assert.That(Directory.GetFileSystemEntries(this.targetFolder), Is.EqualTo(new[] { targetPath }), "Nothing else came about next to the chosen file.");
            Assert.That(document.MainDocumentPart!.Document!.Body!.InnerText, Is.EqualTo("MarsClose to Earth."), "The chosen file holds the document instead of what it held before.");
            Assert.That(File.ReadAllBytes(templatePath), Is.EqualTo(templateContent), "The template stays as it is.");
            Assert.That(StagingFolder.Files(), Is.EquivalentTo(stagedFiles), "The skeleton of the template and the staged document are gone.");
        }
    }

    [Test]
    public async Task AFileWhichIsNoWordDocumentLeavesTheChosenFileAlone()
    {
        var templatePath = Path.Join(this.templateFolder, "template.docx");
        await File.WriteAllBytesAsync(templatePath, [1, 2, 3, 4]);
        var targetPath = Path.Join(this.targetFolder, "Mars.docx");
        await File.WriteAllBytesAsync(targetPath, PREVIOUS_CONTENT);
        var stagedFiles = StagingFolder.Files();

        await Assert.CatchAsync(() => WordDocumentFile.CreateAsync(templatePath, targetPath, MARKDOWN, WordHeadingLevels.AS_THEY_ARE, NullLogger.Instance, CancellationToken.None));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(File.ReadAllBytes(targetPath), Is.EqualTo(PREVIOUS_CONTENT));
            Assert.That(StagingFolder.Files(), Is.EquivalentTo(stagedFiles), "The skeleton of the template and the staged document are gone.");
        }
    }

    [Test]
    public async Task ATemplateTooLargeForTheMemoryLeavesTheChosenFileAlone()
    {
        var templatePath = await this.CreateTemplateAsync();
        var xmlSize = PackageSkeleton.XmlSizeOf(templatePath);
        var targetPath = Path.Join(this.targetFolder, "Mars.docx");
        await File.WriteAllBytesAsync(targetPath, PREVIOUS_CONTENT);
        var stagedFiles = StagingFolder.Files();

        var error = await Assert.ThrowsAsync<DocumentTooLargeException>(() => WordDocumentFile.CreateAsync(templatePath, targetPath, MARKDOWN, WordHeadingLevels.AS_THEY_ARE, xmlSize - 1, NullLogger.Instance, CancellationToken.None));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(error?.TextSize, Is.EqualTo(xmlSize), "The message names the size of the XML, which comes into memory, not the one of the file with its pictures.");
            Assert.That(error?.MaxTextSize, Is.EqualTo(xmlSize - 1));
            Assert.That(File.ReadAllBytes(targetPath), Is.EqualTo(PREVIOUS_CONTENT));
            Assert.That(StagingFolder.Files(), Is.EquivalentTo(stagedFiles), "No skeleton came about.");
        }
    }

    [Test]
    public async Task ATemplateWhoseXmlFitsIntoTheMemoryIsWritten()
    {
        var templatePath = await this.CreateTemplateAsync();
        var targetPath = Path.Join(this.targetFolder, "Mars.docx");

        var isWritten = await WordDocumentFile.CreateAsync(templatePath, targetPath, MARKDOWN, WordHeadingLevels.AS_THEY_ARE, PackageSkeleton.XmlSizeOf(templatePath), NullLogger.Instance, CancellationToken.None);

        Assert.That(isWritten, Is.True);
    }

    [Test]
    public async Task TheTemplateItselfIsNoTarget()
    {
        var templatePath = await this.CreateTemplateAsync();
        var templateContent = await File.ReadAllBytesAsync(templatePath);
        var stagedFiles = StagingFolder.Files();
        var sameFile = Path.Join(this.templateFolder, "..", "templates", Path.GetFileName(templatePath));

        await Assert.ThrowsAsync<ArgumentException>(() => WordDocumentFile.CreateAsync(templatePath, sameFile, MARKDOWN, WordHeadingLevels.AS_THEY_ARE, NullLogger.Instance, CancellationToken.None));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(File.ReadAllBytes(templatePath), Is.EqualTo(templateContent), "The template stays as it is.");
            Assert.That(StagingFolder.Files(), Is.EquivalentTo(stagedFiles), "No skeleton came about.");
        }
    }

    [Test]
    public async Task TheTemplateItselfIsNoTargetOfAFilling()
    {
        var templatePath = await this.CreateTemplateAsync();
        var templateContent = await File.ReadAllBytesAsync(templatePath);
        var filling = new WordTemplateFilling(new(new Dictionary<string, WordSlotFill>(), new Dictionary<string, WordRegionFill>(), [], []), new Dictionary<string, string>(), UnfilledFieldsBehavior.KEEP_SAMPLE, CultureInfo.InvariantCulture);

        await Assert.ThrowsAsync<ArgumentException>(() => WordDocumentFile.CreateAsync(templatePath, templatePath, WordContent.Of(MARKDOWN), filling, WordHeadingLevels.AS_THEY_ARE, NullLogger.Instance, CancellationToken.None));
        Assert.That(File.ReadAllBytes(templatePath), Is.EqualTo(templateContent), "The template stays as it is.");
    }

    [TestCase("template.dotx", true, TestName = "The same path names the template")]
    [TestCase("../templates/template.dotx", true, TestName = "A path through the parent folder names the template")]
    [TestCase("Mars.dotx", false, TestName = "Another file next to the template is no template")]
    public void APathNamesTheTemplateWhenItNamesItsFile(string relativeTarget, bool isTheTemplate)
    {
        var templatePath = Path.Join(this.templateFolder, "template.dotx");
        Assert.That(WordDocumentFile.IsTheTemplate(templatePath, Path.Join(this.templateFolder, relativeTarget)), Is.EqualTo(isTheTemplate));
    }

    private async Task<string> CreateTemplateAsync()
    {
        var templatePath = Path.Join(this.templateFolder, "template.dotx");
        using var template = TestWordTemplate.Create(new TestWordTemplateOptions(AsTemplate: true));
        await File.WriteAllBytesAsync(templatePath, template.ToArray());
        return templatePath;
    }
}