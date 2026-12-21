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
    private const string NOVEL = "# The Novel ä ß € é ø ş ł ж 日本 한\n\n## The First Chapter\n\nIt began.\n\n### The Harbor\n\nThe ship came.\n\n## The Second Chapter\n\nIt ended.";
    private const string RUNNING_HEAD = "{{date}} – {{chapter.title}}";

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
    public void ATemplateWithoutAPlaceholderOfTheContentGetsOnlyItsValues()
    {
        var reading = Read(new TestWordFormTemplateOptions(), body => body.InsertAt(new W.Paragraph(new W.Run(new W.Text("{{date}}, {{meeting.date}}, {{chapter.title}}"))), 0));
        var layout = WordPlaceholderLayout.Of(reading.Outline);
        var values = WordPlaceholderFallback.ValuesOf(layout, TODAY, US_ENGLISH);
        var date = SlotIdsOf(layout, "date").Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(WordPlaceholderFallback.PlanOf(layout, 1, TODAY, US_ENGLISH), Is.Null, "The content would go nowhere, so it replaces the body.");
            Assert.That(values.Slots.Keys, Is.EqualTo(new[] { date }));
            Assert.That(values.Slots[date].Text, Is.EqualTo(WordDates.LongDateOf(TODAY, US_ENGLISH)));
            Assert.That(values.Slots[date].Blocks, Is.Empty, "No placeholder takes the content.");
            Assert.That(values.Generated, Is.EqualTo(SlotIdsOf(layout, "chapter.title")));
            Assert.That(values.Unfilled, Is.EqualTo(SlotIdsOf(layout, "meeting.date")));
            Assert.That(values.Regions, Is.Empty);
        }
    }

    [Test]
    public async Task ATemplateWithoutAPlaceholderOfTheContentFillsItsPlaceholdersAndReplacesItsBody()
    {
        var template = Create(new TestWordFormTemplateOptions(Placeholders: true));
        using (var document = WordprocessingDocument.Open(template, true))
        {
            var templatePart = document.MainDocumentPart!;
            templatePart.Document!.Body!.Elements<W.Paragraph>().Single(paragraph => paragraph.InnerText == " {{content}} ").Remove();
            HeaderWith(templatePart, MINUTES_HEADER_TEXT).Append(new W.Paragraph(new W.Run(new W.Text(RUNNING_HEAD))));
        }

        template.Position = 0;
        var targetPath = await this.ExportAsync(template, NOVEL);

        using var result = WordprocessingDocument.Open(targetPath, false);
        var mainPart = result.MainDocumentPart!;
        var body = mainPart.Document!.Body!;
        var header = HeaderWith(mainPart, MINUTES_HEADER_TEXT);
        var runningHead = header.Elements<W.Paragraph>().Last();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(body.Descendants<W.Paragraph>().Select(paragraph => paragraph.InnerText), Does.Contain("The First Chapter").And.Contain("It began."));
            Assert.That(body.InnerText, Does.Not.Contain(SAMPLE_SUBJECT).And.Not.Contain("{{"), "The content takes the place of the body, together with its sample text and its placeholders.");
            Assert.That(ShownTextOf(runningHead), Is.EqualTo($"{WordDates.LongDateOf(TODAY, US_ENGLISH)} – The First Chapter"));
            Assert.That(runningHead.Descendants<W.FieldCode>().Select(code => code.Text), Is.EqualTo(new[] { " STYLEREF 2 " }), "The content starts with its title, so its chapters stand on the second level.");
            Assert.That(header.Descendants<W.Run>().Where(run => run.InnerText == "{{minutes.number}}").Select(run => run.RunProperties?.Highlight?.Val?.Value), Is.Not.Empty.And.All.EqualTo(W.HighlightColorValues.Yellow), "A placeholder without a value stays marked.");
            Assert.That(new OpenXmlValidator(FileFormatVersions.Office2019).Validate(result), Is.Empty);
        }
    }

    [Test]
    public async Task BelowTheTitleOfATitleBoxTheRunningHeadsShowTheFirstLevel()
    {
        var template = TestWordTemplate.Create(new TestWordTemplateOptions(TitleBox: true));
        using (var document = WordprocessingDocument.Open(template, true))
            HeaderWith(document.MainDocumentPart!, TestWordTemplate.HEADER_TEXT).Append(new W.Paragraph(new W.Run(new W.Text("{{chapter.title}}"))));

        template.Position = 0;
        var targetPath = await this.ExportAsync(template, NOVEL);

        using var result = WordprocessingDocument.Open(targetPath, false);
        var mainPart = result.MainDocumentPart!;
        var runningHead = HeaderWith(mainPart, TestWordTemplate.HEADER_TEXT).Elements<W.Paragraph>().Last();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(mainPart.Document!.Body!.Descendants<W.TextBoxContent>().Select(box => box.InnerText), Has.Some.Contains("The Novel"), "The title box takes the heading the content starts with.");
            Assert.That(runningHead.Descendants<W.FieldCode>().Select(code => code.Text), Is.EqualTo(new[] { " STYLEREF 1 " }), "The writer puts the chapters below the title on the first level.");
            Assert.That(ShownTextOf(runningHead), Is.EqualTo("The First Chapter"));
            Assert.That(new OpenXmlValidator(FileFormatVersions.Office2019).Validate(result), Is.Empty);
        }
    }

    [Test]
    public async Task AnExportWithoutThePlanOfTheAITaskKeepsThePreparedTemplate()
    {
        var targetPath = await this.ExportAsync(Create(new TestWordFormTemplateOptions(Placeholders: true)), MARKDOWN);

        using var document = WordprocessingDocument.Open(targetPath, false);
        var body = document.MainDocumentPart!.Document!.Body!;
        var paragraphs = body.Descendants<W.Paragraph>().Select(paragraph => paragraph.InnerText).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(paragraphs, Does.Contain("Plan").And.Contain("The team agreed on the plan: ä ß € é ø ş ł ж 日本 한."));
            Assert.That(paragraphs, Does.Not.Contain(" {{content}} "));
            Assert.That(paragraphs, Does.Contain(SAMPLE_SUBJECT), "The text around the placeholders stays, unlike when the content replaces the body.");
            Assert.That(body.Descendants<W.FieldCode>().Select(code => code.Text), Has.One.Contains("TOC"));
            Assert.That(body.Descendants<W.Run>().Where(run => run.InnerText == "{{agendaItem.actions}}").Select(run => run.RunProperties?.Highlight?.Val?.Value), Has.All.EqualTo(W.HighlightColorValues.Yellow), "A field of a row stays unfilled and marked.");
            Assert.That(new OpenXmlValidator(FileFormatVersions.Office2019).Validate(document), Is.Empty);
        }
    }

    /// <summary>
    /// Exports the Markdown into the template as an export without the plan of the AI task does.
    /// </summary>
    /// <returns>The path of the document.</returns>
    private async Task<string> ExportAsync(Stream template, string markdown)
    {
        var templatePath = Path.Join(this.testFolder, "Template.docx");
        var targetPath = Path.Join(this.testFolder, "Document ä ß € é ø ş ł ж 日本 한.docx");
        await using (template)
        await using (var file = File.Create(templatePath))
            await template.CopyToAsync(file);

        var placeholders = new WordPlaceholderFallbackOptions(UnfilledFieldsBehavior.HIGHLIGHT_SAMPLE, US_ENGLISH, TODAY);
        var isWritten = await WordDocumentFile.CreateAsync(templatePath, targetPath, markdown, MarkdownWordConverter.HeadingLevelsOf(markdown), NullLogger.Instance, CancellationToken.None, placeholders);
        Assert.That(isWritten, Is.True);
        return targetPath;
    }

    private static IReadOnlyList<string> SlotIdsOf(WordPlaceholderLayout layout, string name) => layout.Placeholders.Single(group => group.Placeholder.Name == name).SlotIds;

    private static W.Header HeaderWith(MainDocumentPart mainPart, string text) => mainPart.HeaderParts.Select(part => part.Header!).Single(header => header.InnerText.Contains(text, StringComparison.Ordinal));

    /// <summary>
    /// Returns the text which a paragraph shows, without the instructions of its fields.
    /// </summary>
    private static string ShownTextOf(W.Paragraph paragraph) => string.Concat(paragraph.Descendants<W.Text>().Select(text => text.Text));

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