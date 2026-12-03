using AIStudio.AIOperations.DocumentStructureAnalysis;
using AIStudio.Settings;
using AIStudio.Tests.Tools.Word;
using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.TemplatePlaceholders;
using AIStudio.Tools.Word;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;

using Microsoft.Extensions.Logging.Abstractions;

using W = DocumentFormat.OpenXml.Wordprocessing;

using static AIStudio.Tests.Tools.Word.TestWordFormTemplate;

namespace AIStudio.Tests.Tools.DocumentTemplateFilling;

/// <summary>
/// Checks what the placeholders of a Word template tell about it without a model, and which ones AI Studio refuses.
/// </summary>
[TestFixture]
public sealed class PlaceholderStructureTests
{
    private string testFolder = string.Empty;

    [SetUp]
    public void CreateFolder() => this.testFolder = Directory.CreateDirectory(Path.Join(Path.GetTempPath(), "mindwork-ai-studio-tests", Guid.NewGuid().ToString("N"))).FullName;

    [TearDown]
    public void RemoveFolder() => Directory.Delete(this.testFolder, true);

    [Test]
    public void APreparedTemplateTellsWhatItsPlacesMean()
    {
        var outline = Read();
        var result = PlaceholderStructure.Of(outline);
        var structure = result.Structure!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(structure.IsPrepared, Is.True);
            Assert.That(structure.Placeholders.Select(placeholder => placeholder.Name), Is.EqualTo(new[] { "meeting.date", "meeting.start", "meeting.end", "meeting.participants", "toc", "content", "meeting.nextDate", "minutes.number" }));
            Assert.That(structure.Placeholders[0].SlotIds, Has.Count.EqualTo(2), "The date of the text and that of the header take the same value.");
            Assert.That(structure.Placeholders.Select(placeholder => placeholder.ValueType), Is.EqualTo(new[] { DocumentValueType.DATE, DocumentValueType.TIME, DocumentValueType.TIME, DocumentValueType.LIST, DocumentValueType.TEXT, DocumentValueType.CONTENT, DocumentValueType.DATE, DocumentValueType.TEXT }));
            Assert.That(structure.Placeholders.Single(placeholder => placeholder.IsGenerated).Name, Is.EqualTo("toc"));
            Assert.That(structure.Placeholders[0].Meaning, Is.EqualTo(Description("meeting.date")), "The meaning comes from the catalog, never from the template.");
            Assert.That(structure.Collections.Single().Id, Is.EqualTo("agendaItem"));
            Assert.That(structure.Collections.Single().Row, Is.EqualTo(2));
            Assert.That(structure.Collections.Single().Block, Is.EqualTo(outline.Blocks.Single(block => block.Kind is WordBlockKind.TABLE).Id));
            Assert.That(structure.Collections.Single().Fields.Select(field => field.Name), Is.EqualTo(new[] { "agendaItem.title", "agendaItem.content", "agendaItem.actions" }));
            Assert.That(structure.Slots.Select(slot => slot.Role), Has.All.EqualTo(DocumentSlotRole.FIXED), "Every slot but the placeholders stays as the template has it, also a form field.");
            Assert.That(structure.Slots.Select(slot => slot.Id), Is.EqualTo(outline.Slots.Select(slot => slot.Id)));
            Assert.That(structure.Regions, Is.Empty);
            Assert.That(structure.DocumentKind, Is.EqualTo("minutes"));
            Assert.That(result.Issues, Is.EqualTo(new[] { new PlaceholderIssue(PlaceholderIssueKind.UNKNOWN_NAME, "meeting.dat", PlaceholderPlace.BODY), new PlaceholderIssue(PlaceholderIssueKind.NOT_PLAIN_TEXT, "title", PlaceholderPlace.BODY) }));
        }
    }

    [Test]
    public void ATemplateWithoutPlaceholdersIsNotPrepared()
    {
        var result = PlaceholderStructure.Of(Read(new TestWordFormTemplateOptions(RowsTable: true)));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Structure, Is.Null);
            Assert.That(result.Issues, Is.Empty);
        }
    }

    [Test]
    public void ATemplateWithUnknownNamesOnlyIsNotPrepared()
    {
        var result = PlaceholderStructure.Of(Read(new TestWordFormTemplateOptions(), body => body.InsertAt(Paragraph("{{meeting.dat}}"), 0)));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Structure, Is.Null, "A typing error makes no template prepared, so it is analyzed as before.");
            Assert.That(result.Issues.Single().Kind, Is.EqualTo(PlaceholderIssueKind.UNKNOWN_NAME));
        }
    }

    [TestCase("Text: {{content}}", PlaceholderIssueKind.NOT_ALONE)]
    [TestCase("{{toc}} and more", PlaceholderIssueKind.NOT_ALONE)]
    [TestCase("{{content}}", PlaceholderIssueKind.CONTENT_TWICE)]
    [TestCase("{{actionItem.task}}", PlaceholderIssueKind.OUTSIDE_ROW)]
    public void APlaceholderWhichBreaksARuleIsReported(string paragraph, PlaceholderIssueKind kind)
    {
        var result = PlaceholderStructure.Of(Read(changeBody: body => body.InsertAt(Paragraph(paragraph), 0)));
        Assert.That(result.Issues.Select(issue => issue.Kind), Does.Contain(kind));
    }

    [Test]
    public void TheContentInAHeaderIsReported()
    {
        var result = PlaceholderStructure.Of(Read(changeHeader: header => header.Append(Paragraph("{{notes}}"))));
        Assert.That(result.Issues, Does.Contain(new PlaceholderIssue(PlaceholderIssueKind.OUTSIDE_BODY, "notes", PlaceholderPlace.HEADER_OR_FOOTER)));
    }

    [Test]
    public void TheContentInATextBoxOfTheBodyIsAccepted()
    {
        var result = PlaceholderStructure.Of(Read(changeBody: body => body.InsertAt(TextBoxParagraph("{{summary}}"), 0)));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Structure!.Placeholders.Select(placeholder => placeholder.Name), Does.Contain("summary"));
            Assert.That(result.Issues.Select(issue => issue.Name), Does.Not.Contain("summary"));
        }
    }

    [Test]
    public void ATableOfContentsInATextBoxIsReported()
    {
        var result = PlaceholderStructure.Of(Read(changeBody: body => body.InsertAt(TextBoxParagraph("{{toc}}"), 0)));
        Assert.That(result.Issues, Does.Contain(new PlaceholderIssue(PlaceholderIssueKind.NOT_SUPPORTED, "toc", PlaceholderPlace.TEXT_BOX)));
    }

    [Test]
    public void ARowHoldsTheFieldsOfOneCollection()
    {
        var result = PlaceholderStructure.Of(Read(changeBody: body => AgendaRowOf(body).Elements<W.TableCell>().Last().Append(Paragraph("{{actionItem.task}}"))));
        Assert.That(result.Issues, Does.Contain(new PlaceholderIssue(PlaceholderIssueKind.SEVERAL_COLLECTIONS, "actionItem.task", PlaceholderPlace.TABLE_ROW, 2)));
    }

    [Test]
    public void ACollectionHasOneRow()
    {
        var result = PlaceholderStructure.Of(Read(changeBody: body =>
        {
            var row = AgendaRowOf(body);
            row.InsertAfterSelf((W.TableRow)row.CloneNode(true));
        }));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Issues.Where(issue => issue.Kind is PlaceholderIssueKind.SEVERAL_ROWS).Select(issue => issue.Number), Has.All.EqualTo(3));
            Assert.That(result.Structure!.Collections.Single().Row, Is.EqualTo(2), "The first row keeps the collection.");
        }
    }

    [Test]
    public void TheContentInARowWhichRepeatsIsReported()
    {
        var result = PlaceholderStructure.Of(Read(changeBody: body => AgendaRowOf(body).Elements<W.TableCell>().Last().Append(Paragraph("{{notes}}"))));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Issues, Does.Contain(new PlaceholderIssue(PlaceholderIssueKind.NOT_SUPPORTED, "notes", PlaceholderPlace.TABLE_ROW, 2)));
            Assert.That(result.Structure!.Placeholders.Select(placeholder => placeholder.Name), Does.Not.Contain("notes"), "Each copy of the row would repeat the blocks.");
        }
    }

    [Test]
    public void ARunningHeadStandsWhereverAValueMay()
    {
        var result = PlaceholderStructure.Of(Read(
            changeBody: body => body.InsertAt(Paragraph("Chapter: {{chapter.title}}, {{section.title}}"), 0).InsertAfterSelf(TextBoxParagraph("{{chapter.title}}")),
            changeHeader: header => header.Append(Paragraph("{{chapter.title}}"))));

        var chapter = result.Structure!.Placeholders.Single(placeholder => placeholder.Name == "chapter.title");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(chapter.IsGenerated, Is.True);
            Assert.That(chapter.SlotIds, Has.Count.EqualTo(3), "Within a sentence, in a text box, and in a header.");
            Assert.That(result.Structure.Placeholders.Select(placeholder => placeholder.Name), Does.Contain("section.title"));
            Assert.That(result.Issues.Select(issue => issue.Name), Does.Not.Contain("chapter.title").And.Not.Contain("section.title"));
        }
    }

    [Test]
    public void ARunningHeadInARowWhichRepeatsIsReported()
    {
        var result = PlaceholderStructure.Of(Read(changeBody: body => AgendaRowOf(body).Elements<W.TableCell>().Last().Append(Paragraph("{{chapter.title}}"))));
        Assert.That(result.Issues, Does.Contain(new PlaceholderIssue(PlaceholderIssueKind.NOT_SUPPORTED, "chapter.title", PlaceholderPlace.TABLE_ROW, 2)));
    }

    [Test]
    public void ARunningHeadTellsNothingAboutTheKindOfTheDocument()
    {
        var result = PlaceholderStructure.Of(Read(new TestWordFormTemplateOptions(), body => body.InsertAt(Paragraph("{{content}}"), 0).InsertAfterSelf(Paragraph("{{section.title}}"))));
        Assert.That(result.Structure!.DocumentKind, Is.EqualTo("document"), "Its prefix, section, would tell a report otherwise.");
    }

    [Test]
    public async Task APreparedTemplateNeedsNoModelToBeAnalyzed()
    {
        var templatePath = Path.Join(this.testFolder, "Minutes ä ß € é ø ş ł ж 日本 한.docx");
        await using (var stream = Create(new TestWordFormTemplateOptions(Placeholders: true)))
        await using (var file = File.Create(templatePath))
            await stream.CopyToAsync(file);

        // Neither a provider resolver nor the AI task nor the filter exists, so any call of them would fail:
        var service = new DocumentTemplateStructureService(new SettingsManager(NullLogger<SettingsManager>.Instance, null!), null!, null!, null!, NullLogger<DocumentTemplateStructureService>.Instance);
        var result = await service.AnalyzeAsync(templatePath, null, null!, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsAnalyzed, Is.True);
            Assert.That(result.Analysis!.Structure.IsPrepared, Is.True);
            Assert.That(result.Analysis.Fingerprints, Has.Count.EqualTo(result.Outline!.Slots.Count));
        }
    }

    private static string Description(string name) => PlaceholderCatalog.TryFind(name, out var placeholder) ? placeholder.Description : string.Empty;

    private static W.TableRow AgendaRowOf(W.Body body) => body.Elements<W.Table>().Single(table => table.InnerText.Contains("agendaItem")).Elements<W.TableRow>().ElementAt(1);

    private static W.Paragraph Paragraph(string text) => new(new W.Run(new W.Text(text) { Space = SpaceProcessingModeValues.Preserve }));

    private static W.Paragraph TextBoxParagraph(string text) => new(new W.Run(TextBoxOf(40, "Text box", 1500, 3000, 4000, 2000, true, Paragraph(text))));

    private static WordTemplateOutline Read(TestWordFormTemplateOptions? options = null, Action<W.Body>? changeBody = null, Action<W.Header>? changeHeader = null)
    {
        using var stream = Create(options ?? new TestWordFormTemplateOptions(Placeholders: true));
        using (var document = WordprocessingDocument.Open(stream, true))
        {
            var mainPart = document.MainDocumentPart!;
            changeBody?.Invoke(mainPart.Document!.Body!);
            if (changeHeader is not null)
                changeHeader(mainPart.HeaderParts.Last().Header!);
        }

        stream.Position = 0;
        using var changed = WordprocessingDocument.Open(stream, false);
        return WordTemplateOutlineReader.Read(changed).Outline;
    }
}