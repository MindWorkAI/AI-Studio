using AIStudio.Settings;
using AIStudio.Tests.Tools.DocumentTemplateFilling;
using AIStudio.Tests.Tools.PowerPoint;
using AIStudio.Tests.Tools.Word;
using AIStudio.Tools;
using AIStudio.Tools.PowerPoint;
using AIStudio.Tools.TemplatePlaceholders;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks what the check of a document template reports to its author: the placeholders AI Studio fills, and those it
/// cannot fill, in Word and in PowerPoint templates.
/// </summary>
[TestFixture]
public sealed class DocumentTemplatePlaceholderCheckTests
{
    private const string TEXT_BEYOND_ASCII = "ä ß € é ø ş ł ж 日本 한";

    private static readonly SlotBounds LEFT_TEXT = new(838_200, 1_825_625, 5_150_000, 4_351_338);
    private static readonly SlotBounds RIGHT_TEXT = new(6_200_000, 1_825_625, 5_150_000, 4_351_338);
    private static readonly SlotBounds FOOTER = new(838_200, 6_356_350, 4_114_800, 365_125);

    private string testFolder = string.Empty;

    [SetUp]
    public void CreateFolder() => this.testFolder = Directory.CreateDirectory(Path.Join(Path.GetTempPath(), "mindwork-ai-studio-tests", Guid.NewGuid().ToString("N"))).FullName;

    [TearDown]
    public void RemoveFolder() => Directory.Delete(this.testFolder, true);

    [Test]
    public async Task AWordTemplateReportsItsPlaceholdersAndWhatAIStudioCannotFill()
    {
        var found = await ReadAsync(await this.WriteAsync($"Minutes {TEXT_BEYOND_ASCII}.docx", TestWordFormTemplate.Create(new TestWordFormTemplateOptions(Placeholders: true))));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(found.Placeholders.Select(placeholder => placeholder.Name), Is.EqualTo(new[] { "meeting.date", "meeting.start", "meeting.end", "meeting.participants", "toc", "content", "meeting.nextDate", "minutes.number", "agendaItem.title", "agendaItem.content", "agendaItem.actions" }), "Each placeholder once, the fields of the row which repeats included.");
            Assert.That(found.Issues, Is.EqualTo(new[] { new PlaceholderIssue(PlaceholderIssueKind.UNKNOWN_NAME, "meeting.dat", PlaceholderPlace.BODY), new PlaceholderIssue(PlaceholderIssueKind.NOT_PLAIN_TEXT, "title", PlaceholderPlace.BODY) }));
            Assert.That(found.PlacesTheContent, Is.True, "The placeholder {{content}} tells where the content goes, so the template needs no analysis.");
        }
    }

    [Test]
    public async Task AWordTemplateWhosePlaceholdersLeaveTheContentOpenReportsThatItNeedsTheAnalysis()
    {
        var found = await ReadAsync(await this.WriteAsync($"Letter {TEXT_BEYOND_ASCII}.docx", TestPartlyPreparedTemplate.Create()));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(found.Placeholders.Select(placeholder => placeholder.Name), Is.EqualTo(new[] { "date" }));
            Assert.That(found.PlacesTheContent, Is.False, "The AI analyzes the rest of the template, so that the content replaces its sample text.");
        }
    }

    [Test]
    public async Task APowerPointTemplateReportsItsTextBoxesItsPromptTextsAndWhatAIStudioCannotFill()
    {
        const string LAYOUT = $"Decisions {TEXT_BEYOND_ASCII}";
        var template = TestTemplate.Create(
            new TestTemplateOptions { MasterTextBoxes = [new TestTextBox(FOOTER, "{{project.name}} · {{date}}")] },
            new TestLayout(
                LAYOUT,
                TestPlaceholder.Title(),
                TestPlaceholder.Text(1, LEFT_TEXT) with { PromptText = "{{minutes.decisions}}" },
                TestPlaceholder.Text(2, RIGHT_TEXT) with { PromptText = "{{minutes.decison}}" }));

        var found = await ReadAsync(await this.WriteAsync($"Slides {TEXT_BEYOND_ASCII}.potx", template));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(found.Placeholders.Select(placeholder => placeholder.Name), Is.EqualTo(new[] { "project.name", "date", "minutes.decisions" }), "A prompt text which is one placeholder counts as well.");
            Assert.That(found.Issues, Is.EqualTo(new[] { new PlaceholderIssue(PlaceholderIssueKind.UNKNOWN_NAME, "minutes.decison", PlaceholderPlace.LAYOUT, null, LAYOUT) }));
            Assert.That(found.PlacesTheContent, Is.Null, "AI Studio never analyzes a PowerPoint template.");
        }
    }

    [Test]
    public async Task ATemplateWithoutPlaceholdersReportsNone()
    {
        var found = await ReadAsync(await this.WriteAsync("Plain.pptx", TestTemplate.Create(new TestLayout("Content", TestPlaceholder.Title(), TestPlaceholder.Text(1, LEFT_TEXT) with { PromptText = "Click to add text" }))));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(found.Placeholders, Is.Empty);
            Assert.That(found.Issues, Is.Empty);
        }
    }

    [Test]
    public void AMissingFileCannotBeChecked()
    {
        Assert.That(async () => await ReadAsync(Path.Join(this.testFolder, $"Missing {TEXT_BEYOND_ASCII}.docx")), Throws.Exception);
    }

    private static Task<DocumentTemplatePlaceholders> ReadAsync(string path) => DocumentTemplatePlaceholderCheck.ReadAsync(new DocumentTemplate(1, Guid.NewGuid().ToString(), Path.GetFileNameWithoutExtension(path), path), NullLogger.Instance, CancellationToken.None);

    private async Task<string> WriteAsync(string fileName, MemoryStream template)
    {
        var path = Path.Join(this.testFolder, fileName);
        await using (template)
        await using (var file = File.Create(path))
            await template.CopyToAsync(file);

        return path;
    }
}