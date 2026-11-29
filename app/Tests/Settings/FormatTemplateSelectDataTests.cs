using AIStudio.Settings;
using AIStudio.Tools;
using AIStudio.Tools.Rust;

namespace AIStudio.Tests.Settings;

/// <summary>
/// Checks which entries a selection of format templates offers, e.g., the one of the Slide Assistant.
/// </summary>
/// <remarks>
/// The choice is the path of a file. Whatever path is chosen now has to stay among the entries, also
/// when no format template names it, or the selection would change it behind the back of the user.
/// </remarks>
[TestFixture]
public sealed class FormatTemplateSelectDataTests
{
    private static readonly FormatTemplate REPORT = TemplateAt("Report", "Report.dotx");
    private static readonly FormatTemplate SLIDES = TemplateAt("Slides", "Slides.potx");
    private static readonly FormatTemplate LECTURE = TemplateAt("Lecture", "Lecture.pptx");
    private static readonly FormatTemplate[] FORMAT_TEMPLATES = [REPORT, SLIDES, LECTURE];

    [Test]
    public void NoTemplateComesFirstAndThenTheTemplatesOfTheKind()
    {
        var entries = ConfigurationSelectDataFactory.GetFormatTemplatesData(FORMAT_TEMPLATES, FileTypes.POWER_POINT_TEMPLATE, string.Empty).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entries.Select(entry => entry.Value), Is.EqualTo(new[] { string.Empty, SLIDES.FilePath, LECTURE.FilePath }), "The Word template serves no presentation.");
            Assert.That(entries.Skip(1).Select(entry => entry.Name), Is.EqualTo(new[] { "Slides", "Lecture" }));
        }
    }

    [Test]
    public void AChosenTemplateIsListedOnce() => Assert.That(ConfigurationSelectDataFactory.GetFormatTemplatesData(FORMAT_TEMPLATES, FileTypes.POWER_POINT_TEMPLATE, SLIDES.FilePath).Count(entry => entry.Value == SLIDES.FilePath), Is.EqualTo(1));

    [Test]
    public void APathWhichNoTemplateNamesStaysAnEntryOfItsOwn()
    {
        var path = Path.Combine(Path.GetTempPath(), "plugin", "Corporate.potx");
        var entries = ConfigurationSelectDataFactory.GetFormatTemplatesData(FORMAT_TEMPLATES, FileTypes.POWER_POINT_TEMPLATE, path).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entries[^1].Value, Is.EqualTo(path));
            Assert.That(entries[^1].Name, Is.EqualTo("Corporate.potx"), "Named after its file.");
        }
    }

    [Test]
    public void TwoTemplatesOfTheSameFileAreListedOnce()
    {
        var copy = SLIDES with { Id = Guid.NewGuid().ToString(), Name = "Slides again" };
        var entries = ConfigurationSelectDataFactory.GetFormatTemplatesData([SLIDES, copy], FileTypes.POWER_POINT_TEMPLATE, string.Empty).ToList();

        Assert.That(entries.Select(entry => entry.Value), Is.EqualTo(new[] { string.Empty, SLIDES.FilePath }), "A selection needs distinct values.");
    }

    [Test]
    public void AnotherSpellingOfThePathNamesTheSameTemplate()
    {
        // A configuration plugin may state the path with a detour, which a file dialog never returns:
        var detour = Path.Combine(Path.GetDirectoryName(SLIDES.FilePath)!, "..", "templates", "Slides.potx");
        var entries = ConfigurationSelectDataFactory.GetFormatTemplatesData(FORMAT_TEMPLATES, FileTypes.POWER_POINT_TEMPLATE, detour).ToList();

        Assert.That(entries.Select(entry => entry.Value), Is.EqualTo(new[] { string.Empty, detour, LECTURE.FilePath }), "The entry of the template keeps the spelling of the choice, so that a select finds it among the entries.");
    }

    [Test]
    public void APathInAnotherCaseNamesTheSameTemplateWhereTheSystemSaysSo()
    {
        var otherCase = SLIDES.FilePath.ToUpperInvariant();
        var entries = ConfigurationSelectDataFactory.GetFormatTemplatesData(FORMAT_TEMPLATES, FileTypes.POWER_POINT_TEMPLATE, otherCase).ToList();

        if (OperatingSystem.IsWindows())
            Assert.That(entries.Select(entry => entry.Value), Is.EqualTo(new[] { string.Empty, otherCase, LECTURE.FilePath }), "Windows does not tell the case of letters apart.");
        else
            Assert.That(entries.Select(entry => entry.Value), Is.EqualTo(new[] { string.Empty, SLIDES.FilePath, LECTURE.FilePath, otherCase }), "Linux and macOS tell the case of letters apart, so the path names another file.");
    }

    [Test]
    public void ByIdNoTemplateComesFirstAndThenTheTemplatesOfTheKind()
    {
        var entries = ConfigurationSelectDataFactory.GetFormatTemplatesData(FORMAT_TEMPLATES, FileTypes.POWER_POINT_TEMPLATE).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entries.Select(entry => entry.Value), Is.EqualTo(new[] { string.Empty, SLIDES.Id, LECTURE.Id }), "The Word template serves no presentation.");
            Assert.That(entries.Skip(1).Select(entry => entry.Name), Is.EqualTo(new[] { "Slides", "Lecture" }));
        }
    }

    [Test]
    public void ByIdTwoTemplatesOfTheSameFileAreTwoEntries()
    {
        var copy = SLIDES with { Id = Guid.NewGuid().ToString(), Name = "Slides again" };
        var entries = ConfigurationSelectDataFactory.GetFormatTemplatesData([SLIDES, copy], FileTypes.POWER_POINT_TEMPLATE).ToList();

        Assert.That(entries.Select(entry => entry.Value), Is.EqualTo(new[] { string.Empty, SLIDES.Id, copy.Id }), "Each one has an ID of its own.");
    }

    [Test]
    public void TheTemplateOfAKindIsFoundByItsId()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(FORMAT_TEMPLATES.FindServing(FileTypes.POWER_POINT_TEMPLATE, SLIDES.Id), Is.EqualTo(SLIDES));
            Assert.That(FORMAT_TEMPLATES.FindServing(FileTypes.POWER_POINT_TEMPLATE, SLIDES.Id.ToUpperInvariant()), Is.EqualTo(SLIDES), "The letters of a GUID have no case.");
        }
    }

    [Test]
    public void AnIdWhichNamesNoTemplateOfTheKindFindsNothing()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(FORMAT_TEMPLATES.FindServing(FileTypes.POWER_POINT_TEMPLATE, REPORT.Id), Is.Null, "The Word template serves no presentation.");
            Assert.That(FORMAT_TEMPLATES.FindServing(FileTypes.POWER_POINT_TEMPLATE, Guid.NewGuid().ToString()), Is.Null, "E.g., a template deleted meanwhile.");
            Assert.That(FORMAT_TEMPLATES.FindServing(FileTypes.POWER_POINT_TEMPLATE, string.Empty), Is.Null, "No template.");
        }
    }

    private static FormatTemplate TemplateAt(string name, string fileName) => new(1, Guid.NewGuid().ToString(), name, Path.Combine(Path.GetTempPath(), "templates", fileName));
}