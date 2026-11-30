using AIStudio.Settings;
using AIStudio.Tools;
using AIStudio.Tools.Rust;

namespace AIStudio.Tests.Settings;

/// <summary>
/// Checks what a document template serves, which decides where the export menu and the Slide Assistant list it.
/// </summary>
[TestFixture]
public sealed class DocumentTemplateTests
{
    [TestCase("Report.docx", Description = "A Word document can serve as a template.")]
    [TestCase("Report.dotx", Description = "A Word template becomes a document when exported into.")]
    [TestCase("REPORT.DOTX", Description = "The case of the extension does not matter.")]
    public void AWordTemplateServesTheExportToWord(string fileName)
    {
        var documentTemplate = TemplateAt(fileName);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(documentTemplate.Serves(FileExportFormat.MICROSOFT_WORD), Is.True);
            Assert.That(documentTemplate.Serves(FileExportFormat.OPEN_DOCUMENT_TEXT), Is.False, "LibreOffice writes no Word template.");
            Assert.That(documentTemplate.Serves(FileExportFormat.HTML), Is.False);
        }
    }

    [TestCase("Slides.potx", Description = "A PowerPoint template serves the Slide Assistant, not the export.")]
    [TestCase("Slides.pptx")]
    [TestCase("Report.pdf", Description = "A file of another kind serves nothing.")]
    public void AnyOtherFileServesNoExportToWord(string fileName) => Assert.That(TemplateAt(fileName).Serves(FileExportFormat.MICROSOFT_WORD), Is.False);

    [TestCase("Slides.potx", true)]
    [TestCase("Slides.pptx", true)]
    [TestCase("SLIDES.POTX", true, Description = "The case of the extension does not matter.")]
    [TestCase("Report.dotx", false, Description = "A Word template serves no presentation.")]
    [TestCase("Report.pdf", false)]
    public void APowerPointTemplateServesTheSlideAssistant(string fileName, bool serves) => Assert.That(TemplateAt(fileName).Serves(FileTypes.POWER_POINT_TEMPLATE), Is.EqualTo(serves));

    [Test]
    public void TheTemplatesOfAKindKeepTheOrderOfTheSettings()
    {
        DocumentTemplate[] documentTemplates = [TemplateAt("Report.dotx"), TemplateAt("Slides.potx"), TemplateAt("Letter.docx"), TemplateAt("Lecture.pptx")];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(documentTemplates.Serving(FileTypes.POWER_POINT_TEMPLATE), Is.EqualTo(new[] { documentTemplates[1], documentTemplates[3] }));
            Assert.That(documentTemplates.Serving(FileTypes.MS_WORD_TEMPLATE), Is.EqualTo(new[] { documentTemplates[0], documentTemplates[2] }));
        }
    }

    [TestCase("Report.dotx", "Word template (.dotx)")]
    [TestCase("Letter.DOCX", "Word template (.docx)", Description = "The extension is shown the same way, however the file spells it.")]
    [TestCase("Slides.potx", "PowerPoint template (.potx)")]
    [TestCase("Lecture.pptx", "PowerPoint template (.pptx)")]
    public void TheTypeNamesTheKindAndTheExtension(string fileName, string typeName) => Assert.That(TemplateAt(fileName).TypeName, Is.EqualTo(typeName));

    [Test]
    public void EveryKindOfDocumentTemplateHasATypeName()
    {
        var unknown = TemplateAt("Notes").TypeName;
        using (Assert.EnterMultipleScope())
        {
            foreach (var extension in FileTypes.DOCUMENT_TEMPLATE.FlattenExtensions())
                Assert.That(TemplateAt($"Template.{extension}").TypeName, Does.Not.StartWith(unknown), $"A document template with the extension .{extension} needs a name of its kind in DocumentTemplateExtensions.TypeName.");
        }
    }

    private static DocumentTemplate TemplateAt(string fileName) => new(1, Guid.NewGuid().ToString(), "Report", Path.Combine(Path.GetTempPath(), "templates", fileName));
}