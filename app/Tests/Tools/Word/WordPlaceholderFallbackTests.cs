using System.Globalization;

using AIStudio.Settings.DataModel;
using AIStudio.Tools.Word;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;

using Microsoft.Extensions.Logging.Abstractions;

using W = DocumentFormat.OpenXml.Wordprocessing;

using static AIStudio.Tests.Tools.Word.TestWordFormTemplate;

namespace AIStudio.Tests.Tools.Word;

/// <summary>
/// Checks how an export fills a template prepared with placeholders without the AI task.
/// </summary>
[TestFixture]
public sealed class WordPlaceholderFallbackTests
{
    private const string MARKDOWN = "## Plan\n\nThe team agreed on the plan: ä ß € é ø ş ł ж 日本 한.";

    private static readonly CultureInfo US_ENGLISH = CultureInfo.GetCultureInfo("en-US");
    private static readonly DateOnly TODAY = new(2026, 12, 3);

    private string testFolder = string.Empty;

    [SetUp]
    public void CreateFolder() => this.testFolder = Directory.CreateDirectory(Path.Join(Path.GetTempPath(), "mindwork-ai-studio-tests", Guid.NewGuid().ToString("N"))).FullName;

    [TearDown]
    public void RemoveFolder() => Directory.Delete(this.testFolder, true);

    [Test]
    public void TheWholeContentGoesIntoThePlaceholderOfTheContent()
    {
        var reading = Read(new TestWordFormTemplateOptions(Placeholders: true));
        var layout = WordPlaceholderLayout.Of(reading.Outline);
        var plan = WordPlaceholderFallback.PlanOf(layout, 2, TODAY, US_ENGLISH)!;
        var content = layout.Placeholders.Single(group => group.Placeholder.Name == "content").SlotIds.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.Slots.Keys, Is.EqualTo(new[] { content }));
            Assert.That(plan.Slots[content].Blocks, Is.EqualTo(new[] { WordBlockReference.OfContent(0), WordBlockReference.OfContent(1) }));
            Assert.That(plan.Generated, Is.EqualTo(layout.Placeholders.Single(group => group.Placeholder.Name == "toc").SlotIds));
            Assert.That(plan.Unfilled, Does.Not.Contain(content));
            Assert.That(plan.Unfilled, Is.SupersetOf(layout.Rows.Single().Fields.SelectMany(field => field.SlotIds)), "The fields of a row stay unfilled as well.");
            Assert.That(plan.Regions, Is.Empty);
        }
    }

    [Test]
    public void TheDateOfTheDocumentIsToday()
    {
        var reading = Read(new TestWordFormTemplateOptions(Placeholders: true), body => body.InsertAt(new W.Paragraph(new W.Run(new W.Text("{{date}}"))), 0));
        var layout = WordPlaceholderLayout.Of(reading.Outline);
        var plan = WordPlaceholderFallback.PlanOf(layout, 1, TODAY, US_ENGLISH)!;
        var date = layout.Placeholders.Single(group => group.Placeholder.Name == "date").SlotIds.Single();
        Assert.That(plan.Slots[date].Text, Is.EqualTo(WordDates.LongDateOf(TODAY, US_ENGLISH)));
    }

    [Test]
    public void TheWholeContentGoesIntoATextBoxOnlyWithoutAnotherPlace()
    {
        var textBox = new W.Paragraph(new W.Run(TextBoxOf(40, "Summary", 1500, 3000, 4000, 2000, true, new W.Paragraph(new W.Run(new W.Text("{{summary}}"))))));
        var withNotes = WordPlaceholderLayout.Of(Read(new TestWordFormTemplateOptions(), body => body.InsertAt(textBox.CloneNode(true), 0).InsertAfterSelf(new W.Paragraph(new W.Run(new W.Text("{{notes}}"))))).Outline);
        var withoutNotes = WordPlaceholderLayout.Of(Read(new TestWordFormTemplateOptions(), body => body.InsertAt(textBox.CloneNode(true), 0)).Outline);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(WordPlaceholderFallback.PlanOf(withNotes, 1, TODAY, US_ENGLISH)!.Slots.Keys, Is.EqualTo(withNotes.Placeholders.Single(group => group.Placeholder.Name == "notes").SlotIds), "A text box rarely holds the room of a whole answer.");
            Assert.That(WordPlaceholderFallback.PlanOf(withoutNotes, 1, TODAY, US_ENGLISH)!.Slots.Keys, Is.EqualTo(withoutNotes.Placeholders.Single(group => group.Placeholder.Name == "summary").SlotIds), "Without another place, the text box takes the content rather than the body.");
        }
    }

    [Test]
    public void ATemplateWithoutAPlaceholderOfTheContentGetsNoPlan()
    {
        var reading = Read(new TestWordFormTemplateOptions(), body => body.InsertAt(new W.Paragraph(new W.Run(new W.Text("{{meeting.date}}"))), 0));
        Assert.That(WordPlaceholderFallback.PlanOf(WordPlaceholderLayout.Of(reading.Outline), 1, TODAY, US_ENGLISH), Is.Null, "The content would go nowhere, so it replaces the body as before.");
    }

    [Test]
    public async Task AnExportWithoutThePlanOfTheAITaskKeepsThePreparedTemplate()
    {
        var templatePath = Path.Join(this.testFolder, "Minutes.docx");
        var targetPath = Path.Join(this.testFolder, "Minutes ä ß € é ø ş ł ж 日本 한.docx");
        await using (var stream = Create(new TestWordFormTemplateOptions(Placeholders: true)))
        await using (var file = File.Create(templatePath))
            await stream.CopyToAsync(file);

        var placeholders = new WordPlaceholderFallbackOptions(UnfilledFieldsBehavior.HIGHLIGHT_SAMPLE, US_ENGLISH, TODAY);
        var isWritten = await WordDocumentFile.CreateAsync(templatePath, targetPath, MARKDOWN, MarkdownWordConverter.HeadingLevelsOf(MARKDOWN), NullLogger.Instance, CancellationToken.None, placeholders);

        using var document = WordprocessingDocument.Open(targetPath, false);
        var body = document.MainDocumentPart!.Document!.Body!;
        var paragraphs = body.Descendants<W.Paragraph>().Select(paragraph => paragraph.InnerText).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(isWritten, Is.True);
            Assert.That(paragraphs, Does.Contain("Plan").And.Contain("The team agreed on the plan: ä ß € é ø ş ł ж 日本 한."));
            Assert.That(paragraphs, Does.Not.Contain(" {{content}} "));
            Assert.That(paragraphs, Does.Contain(SAMPLE_SUBJECT), "The text around the placeholders stays, unlike when the content replaces the body.");
            Assert.That(body.Descendants<W.FieldCode>().Select(code => code.Text), Has.One.Contains("TOC"));
            Assert.That(body.Descendants<W.Run>().Where(run => run.InnerText == "{{agendaItem.actions}}").Select(run => run.RunProperties?.Highlight?.Val?.Value), Has.All.EqualTo(W.HighlightColorValues.Yellow), "A field of a row stays unfilled and marked.");
            Assert.That(new OpenXmlValidator(FileFormatVersions.Office2019).Validate(document), Is.Empty);
        }
    }

    private static WordTemplateReading Read(TestWordFormTemplateOptions options, Action<W.Body>? changeBody = null)
    {
        using var stream = Create(options);
        if (changeBody is not null)
        {
            using (var changed = WordprocessingDocument.Open(stream, true))
                changeBody(changed.MainDocumentPart!.Document!.Body!);

            stream.Position = 0;
        }

        using var document = WordprocessingDocument.Open(stream, false);
        return WordTemplateOutlineReader.Read(document);
    }
}