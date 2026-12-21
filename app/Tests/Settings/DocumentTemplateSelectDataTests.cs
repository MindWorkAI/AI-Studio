using AIStudio.Settings;
using AIStudio.Tools;
using AIStudio.Tools.Rust;

namespace AIStudio.Tests.Settings;

/// <summary>
/// Checks which entries a selection of document templates offers, e.g., the one of the Slide Assistant, and how
/// a choice leads back to its template.
/// </summary>
/// <remarks>
/// The choice is the ID of a document template. An ID which names no template of the kind counts as no template.
/// </remarks>
[TestFixture]
public sealed class DocumentTemplateSelectDataTests
{
    private static readonly DocumentTemplate REPORT = TemplateAt("Report", "Report.dotx");
    private static readonly DocumentTemplate SLIDES = TemplateAt("Slides", "Slides.potx");
    private static readonly DocumentTemplate LECTURE = TemplateAt("Lecture", "Lecture.pptx");
    private static readonly DocumentTemplate[] DOCUMENT_TEMPLATES = [REPORT, SLIDES, LECTURE];

    [Test]
    public void NoTemplateComesFirstAndThenTheTemplatesOfTheKind()
    {
        var entries = ConfigurationSelectDataFactory.GetDocumentTemplatesData(DOCUMENT_TEMPLATES, FileTypes.POWER_POINT_TEMPLATE).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entries.Select(entry => entry.Value), Is.EqualTo(new[] { string.Empty, SLIDES.Id, LECTURE.Id }), "The Word template serves no presentation.");
            Assert.That(entries.Skip(1).Select(entry => entry.Name), Is.EqualTo(new[] { "Slides", "Lecture" }));
        }
    }

    [Test]
    public void TwoTemplatesOfTheSameFileAreTwoEntries()
    {
        var copy = SLIDES with { Id = Guid.NewGuid().ToString(), Name = "Slides again" };
        var entries = ConfigurationSelectDataFactory.GetDocumentTemplatesData([SLIDES, copy], FileTypes.POWER_POINT_TEMPLATE).ToList();

        Assert.That(entries.Select(entry => entry.Value), Is.EqualTo(new[] { string.Empty, SLIDES.Id, copy.Id }), "Each one has an ID of its own.");
    }

    [Test]
    public void TheTemplateOfAKindIsFoundByItsId()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(DOCUMENT_TEMPLATES.FindServing(FileTypes.POWER_POINT_TEMPLATE, SLIDES.Id), Is.EqualTo(SLIDES));
            Assert.That(DOCUMENT_TEMPLATES.FindServing(FileTypes.POWER_POINT_TEMPLATE, SLIDES.Id.ToUpperInvariant()), Is.EqualTo(SLIDES), "The letters of a GUID have no case.");
        }
    }

    [Test]
    public void AnIdWhichNamesNoTemplateOfTheKindFindsNothing()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(DOCUMENT_TEMPLATES.FindServing(FileTypes.POWER_POINT_TEMPLATE, REPORT.Id), Is.Null, "The Word template serves no presentation.");
            Assert.That(DOCUMENT_TEMPLATES.FindServing(FileTypes.POWER_POINT_TEMPLATE, Guid.NewGuid().ToString()), Is.Null, "E.g., a template deleted meanwhile.");
            Assert.That(DOCUMENT_TEMPLATES.FindServing(FileTypes.POWER_POINT_TEMPLATE, string.Empty), Is.Null, "No template.");
        }
    }

    private static DocumentTemplate TemplateAt(string name, string fileName) => new(1, Guid.NewGuid().ToString(), name, Path.Combine(Path.GetTempPath(), "templates", fileName));
}