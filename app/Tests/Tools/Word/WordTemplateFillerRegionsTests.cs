using System.Globalization;

using AIStudio.Settings.DataModel;
using AIStudio.Tools;
using AIStudio.Tools.Word;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;

using Microsoft.Extensions.Logging.Abstractions;

using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using W = DocumentFormat.OpenXml.Wordprocessing;

using static AIStudio.Tests.Tools.Word.TestWordFormTemplate;
using static AIStudio.Tests.Tools.Word.TestWordLists;

namespace AIStudio.Tests.Tools.Word;

/// <summary>
/// Checks how an export writes its content into the regions of a Word template and into the slots which take it.
/// </summary>
/// <remarks>
/// Each test reads the template, plans what goes where as the check of an answer of the AI task would, and fills the
/// template; then it checks the document, also with the validator of the Open XML SDK.
/// </remarks>
[TestFixture]
public sealed class WordTemplateFillerRegionsTests
{
    private const string CONTENT = "## Orbit\n\nClose to Earth: ä ß € é ø ş ł ж 日本 한.\n\n- Phobos\n- Deimos";
    private const string FIRST_NEW_PARAGRAPH = "First new paragraph.";
    private const string SECOND_NEW_PARAGRAPH = "Second new paragraph.";
    private const string KEPT_NOTE = "A note of the subject line.";
    private const string SAMPLE_NOTE_OF_THE_CHAPTER = "A note of the sample chapter.";
    private const string THIRD_INDEX_ENTRY = "Third term, 4";
    private const string DISCLOSURE = "**Written by AI.**";
    private const string DISCLOSURE_TEXT = "Written by AI.";

    private static readonly CultureInfo US_ENGLISH = CultureInfo.GetCultureInfo("en-US");

    private string testFolder = string.Empty;

    [SetUp]
    public void CreateFolder() => this.testFolder = Directory.CreateDirectory(Path.Join(Path.GetTempPath(), "mindwork-ai-studio-tests", Guid.NewGuid().ToString("N"))).FullName;

    [TearDown]
    public void RemoveFolder() => Directory.Delete(this.testFolder, true);

    [Test]
    public void ARegionTakesTheContentWhileEverythingAroundItStays()
    {
        using var stream = Create();
        var before = BodyOf(stream).ChildElements.Select(element => element.OuterXml).ToList();

        var firstBlock = -1;
        var outcome = Fill(stream, CONTENT, map => RegionPlan(firstBlock = IndexOf(map, SAMPLE_CHAPTER), LastIndexOf(map, SAMPLE_TEXT), 0, 1, 2));

        using var document = WordprocessingDocument.Open(stream, false);
        var body = document.MainDocumentPart!.Document!.Body!;
        var after = body.ChildElements.Select(element => element.OuterXml).ToList();
        var heading = body.Elements<W.Paragraph>().Single(paragraph => paragraph.InnerText == "Orbit");
        var sectionEnd = body.Elements<W.Paragraph>().Single(paragraph => paragraph.ParagraphProperties?.SectionProperties is not null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(firstBlock, Is.EqualTo(2));
            Assert.That(after.Take(firstBlock), Is.EqualTo(before.Take(firstBlock)), "The subject line and the page break before the region stay as they are.");
            Assert.That(after.TakeLast(3), Is.EqualTo(before.TakeLast(3)), "The blocks after the region and the last section stay as they are.");
            Assert.That(heading.ParagraphProperties?.ParagraphStyleId?.Val?.Value, Is.EqualTo(HEADING_1_STYLE_ID), "The top heading level of the content becomes the first one of the template.");
            Assert.That(body.InnerText, Does.Contain("Close to Earth: ä ß € é ø ş ł ж 日本 한."));
            Assert.That(body.InnerText, Does.Not.Contain(SAMPLE_TEXT).And.Not.Contain(SAMPLE_CHAPTER), "The sample text of the region goes.");
            Assert.That(sectionEnd.InnerText, Is.EqualTo("Deimos"), "The end of the section moves to the last new paragraph.");
            Assert.That(sectionEnd.ParagraphProperties!.SectionProperties!.Elements<W.HeaderReference>().Count(), Is.EqualTo(2), "The section keeps its headers.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void HeadingsWhichTheTemplateNumbersLeaveTheirOwnNumbersOut()
    {
        const string MARKDOWN = "## 1. Orbit\n\nClose to Earth.\n\n## 2. Moons\n\nTwo of them.";
        using var stream = Create();
        NumberTheChapters(stream);

        var outcome = Fill(stream, MARKDOWN, map => RegionPlan(IndexOf(map, SAMPLE_CHAPTER), LastIndexOf(map, SAMPLE_TEXT), 0, 1, 2, 3));

        using var document = WordprocessingDocument.Open(stream, false);
        var headings = document.MainDocumentPart!.Document!.Body!.Elements<W.Paragraph>().Where(paragraph => paragraph.ParagraphProperties?.ParagraphStyleId?.Val?.Value == HEADING_1_STYLE_ID);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(headings.Select(paragraph => paragraph.InnerText), Is.EqualTo(new[] { "Orbit", "Moons" }), "The template numbers its chapters itself.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ABlockWrittenAnewTakesThePlaceOfTheBlockItReplaces()
    {
        const string MARKDOWN = "Mars is red.[^1]\n\n| Moon | Size |\n|---|---|\n| Phobos | small |\n\n[^1]: Its dust holds iron oxide.";
        using var stream = Create();

        var outcome = Fill(stream, MARKDOWN, map => RewrittenRegionPlan(IndexOf(map, SAMPLE_CHAPTER), LastIndexOf(map, SAMPLE_TEXT), ["# Moons\n\nPhobos is small.[^1]"], WordBlockReference.OfContent(0), WordBlockReference.OfRewritten(0)));

        using var document = WordprocessingDocument.Open(stream, false);
        var body = document.MainDocumentPart!.Document!.Body!;
        var heading = body.Elements<W.Paragraph>().Single(paragraph => paragraph.InnerText == "Moons");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(body.Elements<W.Table>(), Is.Empty, "The block written anew takes the place of the table.");
            Assert.That(heading.ParagraphProperties?.ParagraphStyleId?.Val?.Value, Is.EqualTo(HEADING_1_STYLE_ID));
            Assert.That(body.Elements<W.Paragraph>().Select(paragraph => paragraph.InnerText), Does.Contain("Mars is red.1").And.Contain("Phobos is small.1").And.Contain("1 Its dust holds iron oxide."), "Both refer to the footnote of the content.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void TheFormulasOfTheContentAndOfTheAIBecomeWordFormulas()
    {
        const string MARKDOWN = "# 1. $a$\n\nThe sum $a$.\n\n# 2. Mars\n\nThe text.";
        using var stream = Create();
        NumberTheChapters(stream);

        var outcome = Fill(stream, MARKDOWN, map => RewrittenRegionPlan(IndexOf(map, SAMPLE_CHAPTER), LastIndexOf(map, SAMPLE_TEXT), ["Written with $b$:\n\n$$\nc\n$$"], WordBlockReference.OfContent(0), WordBlockReference.OfContent(1), WordBlockReference.OfRewritten(0)));

        using var document = WordprocessingDocument.Open(stream, false);
        var shown = TestWordFormulas.ShownParagraphsOf(document);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(shown, Does.Contain("[a]·"), "The template numbers its chapters itself, also when nothing but a formula follows the number.");
            Assert.That(shown, Does.Contain("The sum [a].").And.Contain("Written with [b]:").And.Contain("[[c]]"));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void TheMarksOfARegionWrapItsNewContent()
    {
        using var stream = Create(new TestWordFormTemplateOptions(Bookmarks: true, PropertyFields: true));

        var outcome = Fill(stream, $"{FIRST_NEW_PARAGRAPH}\n\n{SECOND_NEW_PARAGRAPH}", (map, outline) => RegionPlan(IndexOf(map, $"Dear {SAMPLE_RECIPIENT},"), IndexOf(map, SECOND_LETTER_PARAGRAPH), 0, 1) with
        {
            // A value for a slot within the region goes with the region:
            Slots = new Dictionary<string, WordSlotFill> { [outline.Slots.Single(slot => slot.Name == RECIPIENT_BOOKMARK).Id] = new("A new recipient", null, null, []) },
        });

        using var document = WordprocessingDocument.Open(stream, false);
        var header = document.MainDocumentPart!.HeaderParts.Select(part => part.Header!).Single(candidate => candidate.InnerText.StartsWith(HEADER_TEXT, StringComparison.Ordinal));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            foreach (var bookmark in new[] { RECIPIENT_BOOKMARK, INSERTION_BOOKMARK, LETTER_BOOKMARK })
                Assert.That(TextWithin(document, bookmark), Is.EqualTo($"{FIRST_NEW_PARAGRAPH}{SECOND_NEW_PARAGRAPH}"), $"The bookmark {bookmark} wraps the new content.");

            Assert.That(document.MainDocumentPart!.Document!.Body!.InnerText, Does.Not.Contain("A new recipient"));
            Assert.That(header.Descendants<W.FieldCode>().Concat<OpenXmlElement>(header.Descendants<W.SimpleField>()), Is.Empty, "The fields which repeated a bookmark within the region become text.");
            Assert.That(header.InnerText, Is.EqualTo($"{HEADER_TEXT}, {SAMPLE_RECIPIENT}, {SAMPLE_RECIPIENT}"), "The fields keep what they showed.");
            Assert.That(BookmarkIssuesOf(document), Is.Empty);
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void BookmarksWhichTakeTheContentWrapIt()
    {
        using var stream = Create(new TestWordFormTemplateOptions(Bookmarks: true));

        var outcome = Fill(stream, $"{FIRST_NEW_PARAGRAPH}\n\n{SECOND_NEW_PARAGRAPH}\n\nAn inserted paragraph.", (_, outline) => SlotPlan(
            new SlotContent(outline.Slots.Single(slot => slot.Name == LETTER_BOOKMARK).Id, [0, 1]),
            new SlotContent(outline.Slots.Single(slot => slot.Name == INSERTION_BOOKMARK).Id, [2])));

        using var document = WordprocessingDocument.Open(stream, false);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(TextWithin(document, LETTER_BOOKMARK), Is.EqualTo($"{FIRST_NEW_PARAGRAPH}{SECOND_NEW_PARAGRAPH}"), "The bookmark around paragraphs wraps the new paragraphs.");
            Assert.That(TextWithin(document, INSERTION_BOOKMARK), Is.EqualTo("An inserted paragraph."), "The bookmark at an empty place wraps the new paragraph.");
            Assert.That(document.MainDocumentPart!.Document!.Body!.InnerText, Does.Not.Contain(FIRST_LETTER_PARAGRAPH).And.Contain($"Dear {SAMPLE_RECIPIENT},"));
            Assert.That(BookmarkIssuesOf(document), Is.Empty);
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ABookmarkWhichTakesTheContentLeavesTheParagraphsItOnlyTouches()
    {
        using var stream = Create(new TestWordFormTemplateOptions(EdgeBookmarks: true));

        var outcome = Fill(stream, $"{FIRST_NEW_PARAGRAPH}\n\n{SECOND_NEW_PARAGRAPH}", (_, outline) => SlotPlan(
            new SlotContent(outline.Slots.Single(slot => slot.Name == CLOSING_BOOKMARK).Id, [0]),
            new SlotContent(outline.Slots.Single(slot => slot.Name == LABELED_BOOKMARK).Id, [1])));

        using var document = WordprocessingDocument.Open(stream, false);
        var texts = document.MainDocumentPart!.Document!.Body!.Elements<W.Paragraph>().Select(paragraph => paragraph.InnerText).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(texts, Does.Contain(CLOSING).And.Contain($"{BOOKMARK_LABEL} "));
            Assert.That(texts, Has.None.EqualTo(SECOND_BODY_PARAGRAPH).And.None.EqualTo(TEXT_BELOW_THE_LABEL));
            Assert.That(TextWithin(document, CLOSING_BOOKMARK), Is.EqualTo(FIRST_NEW_PARAGRAPH));
            Assert.That(BookmarkIssuesOf(document), Is.Empty);
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ANoteOfTextWhichStaysStays()
    {
        using var stream = Create();
        AddNotes(stream);

        var outcome = Fill(stream, "Close to Earth.[^1]\n\n[^1]: Seen from Mars.", map => RegionPlan(IndexOf(map, SAMPLE_CHAPTER), LastIndexOf(map, SAMPLE_TEXT), 0));

        using var document = WordprocessingDocument.Open(stream, false);
        var mainPart = document.MainDocumentPart!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(mainPart.FootnotesPart!.Footnotes!.Elements<W.Footnote>().Select(note => note.Id?.Value), Is.EqualTo(new long?[] { -1, 0, 1 }), "The note of the subject line stays, that of the sample chapter goes.");
            Assert.That(mainPart.Document!.Body!.Elements<W.Paragraph>().First().Descendants<W.FootnoteReference>().Single().Id?.Value, Is.EqualTo(1));
            Assert.That(mainPart.Document.Body.InnerText, Does.Contain("Seen from Mars."), "The footnotes of the content follow the text of the region.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void AReportWithACoverPageAndTwoChapterSectionsStaysValid()
    {
        using var stream = TestWordTemplate.Create(new TestWordTemplateOptions(CoverPage: true, TableOfContents: true, SecondChapterSection: true, Shapes: true));
        var cover = BodyOf(stream).ChildElements[0].OuterXml;

        var outcome = Fill(stream, CONTENT, map => RegionPlan(IndexOf(map, TestWordTemplate.SAMPLE_CHAPTER), map.Blocks.Count - 1, 0, 1, 2));

        using var document = WordprocessingDocument.Open(stream, false);
        var mainPart = document.MainDocumentPart!;
        var body = mainPart.Document!.Body!;
        var lastSection = body.Elements<W.SectionProperties>().Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(body.ChildElements[0].OuterXml, Is.EqualTo(cover), "The cover page stays as it is.");
            Assert.That(body.Descendants<W.SectionProperties>().Count(), Is.EqualTo(2), "The cover page keeps its section; the content runs on in the section in which the region starts.");
            Assert.That(lastSection.GetFirstChild<W.SectionType>(), Is.Null, "The section of the second chapter, which held nothing else, is gone rather than left empty.");
            Assert.That(lastSection.GetFirstChild<W.PageMargin>()?.Bottom?.Value, Is.Not.EqualTo(TestWordTemplate.CHAPTER_BOTTOM_MARGIN));
            Assert.That(body.Descendants<W.FieldCode>().Any(code => code.Text.TrimStart().StartsWith("TOC", StringComparison.Ordinal)), Is.True, "The table of contents keeps its field.");
            Assert.That(mainPart.DocumentSettingsPart?.Settings?.GetFirstChild<W.UpdateFieldsOnOpen>(), Is.Not.Null, "Word updates the table of contents when it opens the document.");
            Assert.That(body.Descendants<W.Hyperlink>(), Is.Empty, "The sample link goes with the region.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void APlanForAnotherVersionOfTheTemplateChangesNothing()
    {
        using var stream = Create();
        var before = BodyOf(stream).OuterXml;

        var outcome = Fill(stream, CONTENT, map => RegionPlan(IndexOf(map, SAMPLE_CHAPTER), LastIndexOf(map, SAMPLE_TEXT), 0), fingerprints => fingerprints.ToDictionary(pair => pair.Key, pair => $"{pair.Value}-changed"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.TEMPLATE_DIFFERS_FROM_ANALYSIS));
            Assert.That(BodyOf(stream).OuterXml, Is.EqualTo(before));
        }
    }

    [Test]
    public void RegionsWhichOverlapChangeNothing()
    {
        using var stream = Create();
        var before = BodyOf(stream).OuterXml;

        var outcome = Fill(stream, CONTENT, map =>
        {
            var first = IndexOf(map, SAMPLE_CHAPTER);
            return new WordFillPlan(new Dictionary<string, WordSlotFill>(), new Dictionary<string, WordRegionFill>
            {
                ["R1"] = new(first, first + 2, [WordBlockReference.OfContent(0)], null),
                ["R2"] = new(first + 1, first + 3, [WordBlockReference.OfContent(1)], null),
            }, [], []);
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.TEMPLATE_NOT_SUPPORTED));
            Assert.That(BodyOf(stream).OuterXml, Is.EqualTo(before));
        }
    }

    [Test]
    public void AlignedColumnsBecomeATableWhoseCellsLieWhereTheColumnsDid()
    {
        using var stream = Create(new TestWordFormTemplateOptions(NoteColumns: true));
        ChangeTemplate(stream, body =>
        {
            var note = body.Elements<W.Paragraph>().Single(paragraph => paragraph.InnerText == SAMPLE_NOTE);
            (note.ParagraphProperties ??= new W.ParagraphProperties()).ParagraphStyleId = new W.ParagraphStyleId { Val = SUBJECT_STYLE_ID };
        });

        var outcome = Fill(stream, CONTENT, map => ColumnsPlan(IndexOf(map, SAMPLE_ENTRY), map.Blocks.Count - 1, ["Entry one", "Note one"], ["**Entry two**", ""]));

        using var document = WordprocessingDocument.Open(stream, false);
        var body = document.MainDocumentPart!.Document!.Body!;
        var table = body.Elements<W.Table>().Single();
        var properties = table.GetFirstChild<W.TableProperties>()!;
        var rows = table.Elements<W.TableRow>().ToList();
        var cellWidths = rows.Select(row => row.Elements<W.TableCell>().Select(cell => cell.TableCellProperties?.TableCellWidth?.Width?.Value).ToList()).ToList();
        int[] widths = [ENTRY_COLUMN_WIDTH + COLUMN_SPACE, NOTE_COLUMN_WIDTH];
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(properties.TableStyle, Is.Null, "The table takes no style, whose borders and spacing would not fit.");
            Assert.That(properties.TableWidth?.Width?.Value, Is.EqualTo(WordNumbers.Write(widths.Sum())));
            Assert.That(properties.TableLayout?.Type?.Value, Is.EqualTo(W.TableLayoutValues.Fixed));
            Assert.That(properties.TableIndentation?.Width?.Value, Is.Zero);
            Assert.That(properties.TableCellMarginDefault?.TableCellLeftMargin?.Width?.Value, Is.Zero);
            Assert.That(properties.TableCellMarginDefault?.TableCellRightMargin?.Width?.Value, Is.Zero);
            Assert.That(properties.TableBorders?.ChildElements.OfType<W.BorderType>().Select(border => border.Val?.Value).ToList(), Has.Count.EqualTo(6).And.All.EqualTo(W.BorderValues.Nil));
            Assert.That(table.GetFirstChild<W.TableGrid>()!.Elements<W.GridColumn>().Select(column => column.Width?.Value), Is.EqualTo(widths.Select(WordNumbers.Write)));
            Assert.That(cellWidths, Has.All.EqualTo(widths.Select(WordNumbers.Write)), "Every row has a cell for each column, as wide as the grid says.");
            Assert.That(rows.Select(row => row.Elements<W.TableCell>().First().TableCellProperties?.TableCellMargin?.RightMargin?.Width?.Value), Has.All.EqualTo(WordNumbers.Write(COLUMN_SPACE)), "The margin keeps the space between the columns free.");
            Assert.That(rows.Select(row => row.Elements<W.TableCell>().Last().TableCellProperties?.TableCellMargin), Has.All.Null);
            Assert.That(rows.Select(row => string.Join('|', row.Elements<W.TableCell>().Select(cell => cell.InnerText))), Is.EqualTo(new[] { "Entry one|Note one", "Entry two|" }));
            Assert.That(rows[0].Elements<W.TableCell>().Last().Elements<W.Paragraph>().First().ParagraphProperties?.ParagraphStyleId?.Val?.Value, Is.EqualTo(SUBJECT_STYLE_ID), "A cell takes the style the sample uses in its column.");
            Assert.That(rows[0].Elements<W.TableCell>().First().Elements<W.Paragraph>().First().ParagraphProperties?.ParagraphStyleId, Is.Null);
            Assert.That(body.Elements<W.SectionProperties>().Single().GetFirstChild<W.Columns>(), Is.Null, "The section runs in a single column.");
            Assert.That(body.Descendants<W.Break>().Where(element => element.Type?.Value == W.BreakValues.Column), Is.Empty, "No break of a column stays behind.");
            Assert.That(table.NextSibling(), Is.TypeOf<W.Paragraph>(), "The body ends with a paragraph.");
            Assert.That(table.PreviousSibling(), Is.Not.TypeOf<W.Table>());
            Assert.That(body.InnerText, Does.Not.Contain(SAMPLE_ENTRY).And.Not.Contain(SAMPLE_NOTE));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ACellOfAlignedColumnsShowsTheNumberOfAFootnoteOfTheContent()
    {
        using var stream = Create(new TestWordFormTemplateOptions(NoteColumns: true));

        var outcome = Fill(stream, "Mars is red.[^1] Venus is hot.[^2]\n\n[^1]: Its dust holds iron oxide.\n\n[^2]: Its air holds carbon dioxide.", map => ColumnsPlan(IndexOf(map, SAMPLE_ENTRY), map.Blocks.Count - 1, ["Venus[^2]", "[Hot](https://example.org/venus)"]));

        using var document = WordprocessingDocument.Open(stream, false);
        var table = document.MainDocumentPart!.Document!.Body!.Elements<W.Table>().Single();
        var cells = table.Descendants<W.TableCell>().ToList();
        var raised = cells[0].Descendants<W.Run>().Where(run => run.RunProperties?.VerticalTextAlignment?.Val?.Value == W.VerticalPositionValues.Superscript).Select(run => run.InnerText);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(cells.Select(cell => cell.InnerText), Is.EqualTo(new[] { "Venus2", "Hot" }), "The cell shows the number the footnote has in the content, not its mark.");
            Assert.That(raised, Is.EqualTo(new[] { "2" }));
            Assert.That(cells[1].Descendants<W.Hyperlink>(), Is.Not.Empty);
            Assert.That(table.ElementsAfter().OfType<W.Paragraph>().Take(3).Select(paragraph => paragraph.InnerText), Is.EqualTo(new[] { string.Empty, "1 Its dust holds iron oxide.", "2 Its air holds carbon dioxide." }), "Without another place, the footnotes follow the table.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ASingleColumnBecomesATableAsWideAsTheText()
    {
        using var stream = Create();
        var section = BodyOf(stream).Descendants<W.SectionProperties>().First();
        var margins = section.GetFirstChild<W.PageMargin>()!;
        var textWidth = (int)section.GetFirstChild<W.PageSize>()!.Width!.Value - (int)margins.Left!.Value - (int)margins.Right!.Value;

        var outcome = Fill(stream, CONTENT, map => ColumnsPlan(IndexOf(map, SAMPLE_CHAPTER), LastIndexOf(map, SAMPLE_TEXT), ["One"], ["Two"]));

        using var document = WordprocessingDocument.Open(stream, false);
        var table = document.MainDocumentPart!.Document!.Body!.Elements<W.Table>().Single();
        var sectionEnd = table.NextSibling<W.Paragraph>()!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(table.GetFirstChild<W.TableProperties>()!.TableWidth?.Width?.Value, Is.EqualTo(WordNumbers.Write(textWidth)));
            Assert.That(table.GetFirstChild<W.TableGrid>()!.Elements<W.GridColumn>().Select(column => column.Width?.Value), Is.EqualTo(new[] { WordNumbers.Write(textWidth) }));
            Assert.That(table.Descendants<W.TableCellMargin>(), Is.Empty);
            Assert.That(sectionEnd.ParagraphProperties?.SectionProperties?.Elements<W.HeaderReference>().Count(), Is.EqualTo(2), "The paragraph after the table ends the section.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ListsMoveInByAThirdOfTheirColumnAtMost()
    {
        using var stream = Create(new TestWordFormTemplateOptions(NoteColumns: true));

        var outcome = Fill(stream, CONTENT, map => ColumnsPlan(IndexOf(map, SAMPLE_ENTRY), map.Blocks.Count - 1, [NESTED_LIST, NESTED_LIST]));

        using var document = WordprocessingDocument.Open(stream, false);
        var mainPart = document.MainDocumentPart!;
        var numbering = mainPart.NumberingDefinitionsPart!.Numbering!;
        var cells = mainPart.Document!.Body!.Elements<W.Table>().Single().Elements<W.TableRow>().Single().Elements<W.TableCell>().ToList();
        var notes = cells[1].Elements<W.Paragraph>().ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(cells[0].Elements<W.Paragraph>().Select(paragraph => TextStartOf(paragraph, numbering)), Is.EqualTo(TextStartsOfNestedList(ENTRY_COLUMN_WIDTH / 3)), "The wide column holds two levels as the numbering says.");
            Assert.That(notes.Select(paragraph => TextStartOf(paragraph, numbering)), Is.EqualTo(TextStartsOfNestedList(NOTE_COLUMN_WIDTH / 3)), "Two thirds of the narrow column stay for the text.");
            Assert.That(TextStartsOfNestedList(NOTE_COLUMN_WIDTH / 3).Distinct().Count(), Is.EqualTo(2), "The test shows the limit only when the narrow column needs it.");
            Assert.That(notes.Select(paragraph => paragraph.ParagraphProperties?.NumberingProperties?.NumberingLevelReference?.Val?.Value), Is.EqualTo(new int?[] { 0, 1, 2, null }), "The levels keep their bullets.");
            Assert.That(WordNumbers.Read(notes[1].ParagraphProperties?.Indentation?.Hanging?.Value), Is.GreaterThan(0).And.LessThan(NOTE_COLUMN_WIDTH / 3), "The bullet stands left of the text, within the column.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ListsOfARegionInColumnsMoveInByAThirdOfTheNarrowestColumnAtMost()
    {
        using var stream = Create(new TestWordFormTemplateOptions(NoteColumns: true));

        var outcome = Fill(stream, NESTED_LIST, map => RegionPlan(IndexOf(map, SAMPLE_ENTRY), map.Blocks.Count - 1, 0));

        using var document = WordprocessingDocument.Open(stream, false);
        var mainPart = document.MainDocumentPart!;
        var body = mainPart.Document!.Body!;
        var items = body.Elements<W.Paragraph>().SkipWhile(paragraph => paragraph.InnerText != "One").Take(4).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(items.Select(paragraph => TextStartOf(paragraph, mainPart.NumberingDefinitionsPart!.Numbering!)), Is.EqualTo(TextStartsOfNestedList(NOTE_COLUMN_WIDTH / 3)), "The text may flow into the narrow column.");
            Assert.That(body.Elements<W.SectionProperties>().Single().GetFirstChild<W.Columns>(), Is.Not.Null, "The section keeps its columns.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ListsInATextBoxMoveInByAThirdOfItAtMost()
    {
        using var stream = Create(new TestWordFormTemplateOptions(TextBox: true));

        var outcome = Fill(stream, NESTED_LIST, (_, outline) => SlotPlan(new SlotContent(outline.Slots.Single(slot => slot.Sample == SAMPLE_NUMBER).Id, [0])));

        using var document = WordprocessingDocument.Open(stream, false);
        var mainPart = document.MainDocumentPart!;
        var box = mainPart.Document!.Body!.Descendants<W.TextBoxContent>().Single(content => content.InnerText.StartsWith("One", StringComparison.Ordinal));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(box.Elements<W.Paragraph>().Select(paragraph => TextStartOf(paragraph, mainPart.NumberingDefinitionsPart!.Numbering!)), Is.EqualTo(TextStartsOfNestedList(NUMBER_BOX_WIDTH / 3)));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ListsInACellMoveInByAThirdOfItsWidthAtMost()
    {
        const int CELL_WIDTH = 2400;
        using var stream = Create(new TestWordFormTemplateOptions(PropertiesTable: true));
        ChangeTemplate(stream, body =>
        {
            foreach (var width in body.Descendants<W.TableCellWidth>())
            {
                width.Width = WordNumbers.Write(CELL_WIDTH);
                width.Type = W.TableWidthUnitValues.Dxa;
            }
        });

        var outcome = Fill(stream, NESTED_LIST, (_, outline) => SlotPlan(new SlotContent(outline.Slots.First(slot => slot.Kind is WordSlotKind.TABLE_CELL).Id, [0])));

        using var document = WordprocessingDocument.Open(stream, false);
        var mainPart = document.MainDocumentPart!;
        var cell = mainPart.Document!.Body!.Descendants<W.TableCell>().Single(candidate => candidate.InnerText.StartsWith("One", StringComparison.Ordinal));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(cell.Elements<W.Paragraph>().Select(paragraph => TextStartOf(paragraph, mainPart.NumberingDefinitionsPart!.Numbering!)), Is.EqualTo(TextStartsOfNestedList(CELL_WIDTH / 3)));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void RowsWhichDoNotFitTheColumnsChangeNothing()
    {
        using var stream = Create(new TestWordFormTemplateOptions(NoteColumns: true));
        var before = BodyOf(stream).OuterXml;

        var outcome = Fill(stream, CONTENT, map => ColumnsPlan(IndexOf(map, SAMPLE_ENTRY), map.Blocks.Count - 1, ["Entry", "Note", "Third"]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.TEMPLATE_NOT_SUPPORTED));
            Assert.That(BodyOf(stream).OuterXml, Is.EqualTo(before));
        }
    }

    [Test]
    public void ATableTakesTheRowsBelowTheRowsWhichStay()
    {
        using var stream = Create(new TestWordFormTemplateOptions(RowsTable: true, RowsTableHeader: true));

        var outcome = Fill(stream, CONTENT, map => TablePlan(TableIndexOf(map), 1, ["Venus", "Hot"], ["Mars", "Red"], ["Jupiter", "Big"]));

        using var document = WordprocessingDocument.Open(stream, false);
        var body = document.MainDocumentPart!.Document!.Body!;
        var table = body.Elements<W.Table>().Single();
        var rows = table.Elements<W.TableRow>().ToList();
        var newRows = rows.Skip(1).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(rows.Select(row => string.Join('|', row.Elements<W.TableCell>().Select(cell => cell.InnerText))), Is.EqualTo(new[] { $"{ENTRY_COLUMN_LABEL}|{NOTE_COLUMN_LABEL}", "Venus|Hot", "Mars|Red", "Jupiter|Big" }), "The row which names the columns stays, the samples and the row of more go.");
            Assert.That(rows[0].TableRowProperties?.GetFirstChild<W.TableHeader>(), Is.Not.Null, "Word still repeats the row which stays on every page.");
            Assert.That(table.GetFirstChild<W.TableProperties>()!.TableBorders, Is.Not.Null, "The table keeps its own formatting.");
            Assert.That(newRows.SelectMany(row => row.Elements<W.TableCell>()).Select(cell => cell.TableCellProperties?.TableCellWidth?.Width?.Value), Is.EqualTo(Enumerable.Repeat(new[] { WordNumbers.Write(ENTRY_CELL_WIDTH), WordNumbers.Write(NOTE_CELL_WIDTH) }, 3).SelectMany(widths => widths)), "Each cell keeps the properties of its pattern.");
            Assert.That(newRows.SelectMany(row => row.Descendants<W.Paragraph>()).Select(paragraph => paragraph.ParagraphProperties?.ParagraphStyleId?.Val?.Value), Has.All.EqualTo(ROW_STYLE_ID), "The text takes the style of the sample in its cell.");
            Assert.That(newRows.Select(row => row.TableRowProperties?.GetFirstChild<W.TableRowHeight>()?.HeightType?.Value), Has.All.EqualTo(W.HeightRuleValues.AtLeast), "A row of an exact height grows with its text.");
            Assert.That(newRows.Select(row => row.TableRowProperties?.GetFirstChild<W.TableRowHeight>()?.Val?.Value), Has.All.EqualTo((uint)ROW_HEIGHT));
            Assert.That(body.InnerText, Does.Not.Contain(SAMPLE_ENTRY).And.Not.Contain(MORE_ROWS));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void AShapeOnThePageInTheSampleRowsOfATableStays()
    {
        using var stream = Create(new TestWordFormTemplateOptions(RowsTable: true, RowsTableHeader: true));
        ChangeTemplate(stream, body => body.Elements<W.Table>().Single().Elements<W.TableRow>().ElementAt(1).Descendants<W.Paragraph>().First().Append(ShapeOnThePage(901)));
        var shapesBefore = BodyOf(stream).Descendants<DW.Anchor>().Count();

        var outcome = Fill(stream, CONTENT, map => TablePlan(TableIndexOf(map), 1, ["Venus", "Hot"]));

        using var document = WordprocessingDocument.Open(stream, false);
        var body = document.MainDocumentPart!.Document!.Body!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(body.Descendants<DW.Anchor>().Count(), Is.EqualTo(shapesBefore), "A shape placed on the page belongs to the design, not to the sample row.");
            Assert.That(body.Elements<W.Table>().Single().Descendants<DW.Anchor>(), Is.Empty, "The rows of the content replace the sample row, so a paragraph after the table holds the shape.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void AShapeOnThePageInARowOfATableWhichStaysShowsOnce()
    {
        using var stream = Create(new TestWordFormTemplateOptions(RowsTable: true, RowsTableHeader: true));
        ChangeTemplate(stream, body => body.Elements<W.Table>().Single().Elements<W.TableRow>().First().Descendants<W.Paragraph>().First().Append(ShapeOnThePage(902)));
        var shapesBefore = BodyOf(stream).Descendants<DW.Anchor>().Count();

        var outcome = Fill(stream, CONTENT, map => TablePlan(TableIndexOf(map), 1, ["Venus", "Hot"]));

        using var document = WordprocessingDocument.Open(stream, false);
        var body = document.MainDocumentPart!.Document!.Body!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(body.Descendants<DW.Anchor>().Count(), Is.EqualTo(shapesBefore), "The row which stays keeps its shape, which no paragraph repeats.");
            Assert.That(body.Elements<W.Table>().Single().Elements<W.TableRow>().First().Descendants<DW.Anchor>().Count(), Is.EqualTo(1));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ATableKeepsTheRowsAtItsEndBelowTheRowsOfTheContent()
    {
        using var stream = Create(new TestWordFormTemplateOptions(RowsTable: true, RowsTableHeader: true, RowsTableSum: true));

        var outcome = Fill(stream, CONTENT, map => TablePlanWithLastRows(TableIndexOf(map), 1, 1, ["Venus", "Hot"], ["Mars", "Red"]));

        using var document = WordprocessingDocument.Open(stream, false);
        var body = document.MainDocumentPart!.Document!.Body!;
        var rows = body.Elements<W.Table>().Single().Elements<W.TableRow>().ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(rows.Select(row => string.Join('|', row.Elements<W.TableCell>().Select(cell => cell.InnerText))), Is.EqualTo(new[] { $"{ENTRY_COLUMN_LABEL}|{NOTE_COLUMN_LABEL}", "Venus|Hot", "Mars|Red", $"{SUM_LABEL}|{SUM_VALUE}" }), "The rows of the content go between the row which names the columns and the row with the sum.");
            Assert.That(body.InnerText, Does.Not.Contain(SAMPLE_ENTRY).And.Not.Contain(MORE_ROWS));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ATableWithoutRowsOfTheContentKeepsTheRowsAtItsEnd()
    {
        using var stream = Create(new TestWordFormTemplateOptions(RowsTable: true, RowsTableSum: true));

        var outcome = Fill(stream, CONTENT, map => TablePlanWithLastRows(TableIndexOf(map), 0, 1));

        using var document = WordprocessingDocument.Open(stream, false);
        var rows = document.MainDocumentPart!.Document!.Body!.Elements<W.Table>().Single().Elements<W.TableRow>().ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(rows.Select(row => string.Join('|', row.Elements<W.TableCell>().Select(cell => cell.InnerText))), Is.EqualTo(new[] { $"{SUM_LABEL}|{SUM_VALUE}" }));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void RowsWhichStayAndLeaveNoPatternChangeNothing()
    {
        using var stream = Create(new TestWordFormTemplateOptions(RowsTable: true, RowsTableHeader: true, RowsTableSum: true));
        var before = BodyOf(stream).OuterXml;

        var outcome = Fill(stream, CONTENT, map => TablePlanWithLastRows(TableIndexOf(map), 1, 4, ["Venus", "Hot"]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.TEMPLATE_NOT_SUPPORTED));
            Assert.That(BodyOf(stream).OuterXml, Is.EqualTo(before));
        }
    }

    [Test]
    public void ACellOfATableTakesBlocksOfTheContentBesideANote()
    {
        const string MARKDOWN = "## Orbit\n\nMars is red.[^1]\n\n## Moons\n\nTwo of them.\n\n[^1]: Its dust holds iron oxide.";
        using var stream = Create(new TestWordFormTemplateOptions(RowsTable: true));

        var outcome = Fill(stream, MARKDOWN, map => CellsPlan(TableIndexOf(map), TableIndexOf(map), 0, [BlocksCell(0, 1), new([], "Ms. Example checks it.")], [BlocksCell(2, 3), new([], string.Empty)]));

        using var document = WordprocessingDocument.Open(stream, false);
        var table = document.MainDocumentPart!.Document!.Body!.Elements<W.Table>().Single();
        var rows = table.Elements<W.TableRow>().ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(rows.Select(row => row.Elements<W.TableCell>().Select(TextOfCell)), Is.EqualTo(new[] { new[] { "Orbit|Mars is red.1", "Ms. Example checks it." }, new[] { "Moons|Two of them.", string.Empty } }), "The blocks of the content stand word for word in their cells.");
            Assert.That(rows[0].Elements<W.TableCell>().First().Elements<W.Paragraph>().First().ParagraphProperties?.ParagraphStyleId?.Val?.Value, Is.EqualTo(HEADING_1_STYLE_ID), "A heading of the content stays a heading in its cell.");
            Assert.That(table.ElementsAfter().OfType<W.Paragraph>().Select(paragraph => paragraph.InnerText), Does.Contain("1 Its dust holds iron oxide."), "The footnote of a block in a cell follows the table.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ACellOfTheColumnsOfASectionTakesBlocksOfTheContent()
    {
        using var stream = Create(new TestWordFormTemplateOptions(NoteColumns: true));

        var outcome = Fill(stream, CONTENT, map => CellsPlan(IndexOf(map, SAMPLE_ENTRY), map.Blocks.Count - 1, 0, [BlocksCell(1, 2), new([], "Checked.")]));

        using var document = WordprocessingDocument.Open(stream, false);
        var table = document.MainDocumentPart!.Document!.Body!.Elements<W.Table>().Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(table.Elements<W.TableRow>().Single().Elements<W.TableCell>().Select(TextOfCell), Is.EqualTo(new[] { "Close to Earth: ä ß € é ø ş ł ж 日本 한.|Phobos|Deimos", "Checked." }));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ATableWithoutRowsWhichStayKeepsOnlyTheRowsOfTheContent()
    {
        using var stream = Create(new TestWordFormTemplateOptions(RowsTable: true));

        var outcome = Fill(stream, CONTENT, map => TablePlan(TableIndexOf(map), 0, ["Venus", NESTED_LIST]));

        using var document = WordprocessingDocument.Open(stream, false);
        var mainPart = document.MainDocumentPart!;
        var body = mainPart.Document!.Body!;
        var cells = body.Elements<W.Table>().Single().Elements<W.TableRow>().Single().Elements<W.TableCell>().ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(cells[0].InnerText, Is.EqualTo("Venus"));
            Assert.That(cells[1].Elements<W.Paragraph>().Select(paragraph => TextStartOf(paragraph, mainPart.NumberingDefinitionsPart!.Numbering!)), Is.EqualTo(TextStartsOfNestedList(NOTE_CELL_WIDTH / 3)), "A list moves in by a third of its cell at most.");
            Assert.That(body.Elements<W.SectionProperties>().Single().GetFirstChild<W.Columns>(), Is.Null, "The section had a single column and keeps it.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ATableWithoutRowsGoes()
    {
        using var stream = Create(new TestWordFormTemplateOptions(RowsTable: true));

        var outcome = Fill(stream, CONTENT, map => TablePlan(TableIndexOf(map), 0));

        using var document = WordprocessingDocument.Open(stream, false);
        var body = document.MainDocumentPart!.Document!.Body!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(body.Elements<W.Table>(), Is.Empty);
            Assert.That(body.InnerText, Does.Not.Contain(SAMPLE_ENTRY));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ATableWiderThanTheColumnsOfItsSectionSwitchesItToASingleColumn()
    {
        using var stream = Create(new TestWordFormTemplateOptions(NoteColumns: true, RowsTable: true));

        var outcome = Fill(stream, CONTENT, map => TablePlan(TableIndexOf(map), 0, ["Venus", "Hot"]));

        using var document = WordprocessingDocument.Open(stream, false);
        var body = document.MainDocumentPart!.Document!.Body!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(body.Elements<W.SectionProperties>().Single().GetFirstChild<W.Columns>(), Is.Null);
            Assert.That(body.Elements<W.Table>().Single().InnerText, Is.EqualTo("VenusHot"));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ATableWhichFitsIntoAColumnKeepsTheColumnsOfItsSection()
    {
        const int NARROW_WIDTH = 2000;
        using var stream = Create(new TestWordFormTemplateOptions(NoteColumns: true, RowsTable: true));
        ChangeTemplate(stream, body =>
        {
            foreach (var column in body.Descendants<W.GridColumn>())
                column.Width = WordNumbers.Write(NARROW_WIDTH);
        });

        var outcome = Fill(stream, CONTENT, map => TablePlan(TableIndexOf(map), 0, ["Venus", "Hot"]));

        using var document = WordprocessingDocument.Open(stream, false);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(document.MainDocumentPart!.Document!.Body!.Elements<W.SectionProperties>().Single().GetFirstChild<W.Columns>(), Is.Not.Null);
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void TheFootnotesFollowATableAndABookmarkOfARemovedRowWrapsIt()
    {
        const string BOOKMARK = "SampleRows";
        using var stream = Create(new TestWordFormTemplateOptions(RowsTable: true));
        ChangeTemplate(stream, body =>
        {
            var paragraph = body.Descendants<W.Paragraph>().First(candidate => candidate.InnerText == $"{SAMPLE_ENTRY} 2");
            paragraph.PrependChild(new W.BookmarkStart { Id = "7", Name = BOOKMARK });
            paragraph.Append(new W.BookmarkEnd { Id = "7" });
        });

        var outcome = Fill(stream, "Mars is red.[^1]\n\n[^1]: Its dust holds iron oxide.", map => TablePlan(TableIndexOf(map), 0, ["Mars[^1]", "Red"]));

        using var document = WordprocessingDocument.Open(stream, false);
        var body = document.MainDocumentPart!.Document!.Body!;
        var table = body.Elements<W.Table>().Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(table.ElementsAfter().OfType<W.Paragraph>().Take(3).Select(paragraph => paragraph.InnerText), Does.Contain("1 Its dust holds iron oxide."), "Without another place, the footnotes follow the table.");
            Assert.That(TextWithin(document, BOOKMARK), Does.StartWith("Mars1Red"), "The bookmark of a removed row wraps the new table.");
            Assert.That(table.Descendants<W.BookmarkStart>(), Is.Empty, "The copy of the table carries no copy of the bookmark.");
            Assert.That(BookmarkIssuesOf(document), Is.Empty);
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void TheNoticeThatAIGeneratedTheContentFollowsItBeforeItsFootnotes()
    {
        using var stream = Create();

        var outcome = Fill(stream, "Mars is red.[^1]\n\n[^1]: Its dust holds iron oxide.", map => RegionPlan(IndexOf(map, SAMPLE_CHAPTER), LastIndexOf(map, SAMPLE_TEXT), 0), disclosure: DISCLOSURE);

        using var document = WordprocessingDocument.Open(stream, false);
        var texts = document.MainDocumentPart!.Document!.Body!.Elements<W.Paragraph>().Select(paragraph => paragraph.InnerText).Where(paragraph => paragraph.Length > 0).ToList();
        var text = texts.FindIndex(paragraph => paragraph.StartsWith("Mars is red.", StringComparison.Ordinal));
        var notice = texts.IndexOf(DISCLOSURE_TEXT);
        var footnote = texts.FindIndex(paragraph => paragraph.Contains("Its dust holds iron oxide.", StringComparison.Ordinal));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(text, Is.Not.Negative);
            Assert.That(notice, Is.EqualTo(text + 1), "The notice follows the content of the region.");
            Assert.That(footnote, Is.EqualTo(notice + 1), "The footnotes come last, as in an export without a template.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void TheNoticeThatAIGeneratedTheContentStaysWhenThePlanLeavesOutEveryBlock()
    {
        using var stream = Create();

        var outcome = Fill(stream, CONTENT, map => RegionPlan(IndexOf(map, SAMPLE_CHAPTER), LastIndexOf(map, SAMPLE_TEXT)) with { Omitted = [0, 1, 2] }, disclosure: DISCLOSURE);

        using var document = WordprocessingDocument.Open(stream, false);
        var body = document.MainDocumentPart!.Document!.Body!;
        var sectionEnd = body.Elements<W.Paragraph>().Single(paragraph => paragraph.ParagraphProperties?.SectionProperties is not null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(body.InnerText, Does.Not.Contain("Orbit").And.Not.Contain(SAMPLE_TEXT));
            Assert.That(sectionEnd.InnerText, Is.EqualTo(DISCLOSURE_TEXT), "The AI task never sees the notice, so it cannot leave it out: the notice takes the place of the region.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void TheNoticeThatAIGeneratedTheContentEndsTheBodyWithoutAPlaceForBlocks()
    {
        using var stream = Create();

        // A plan which fills no region and no slot with blocks, as for a form whose slots take values only:
        var outcome = Fill(stream, CONTENT, _ => new WordFillPlan(new Dictionary<string, WordSlotFill>(), new Dictionary<string, WordRegionFill>(), [], []) { Omitted = [0, 1, 2] }, disclosure: DISCLOSURE);

        using var document = WordprocessingDocument.Open(stream, false);
        var body = document.MainDocumentPart!.Document!.Body!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(body.LastChild, Is.InstanceOf<W.SectionProperties>(), "The last section keeps its properties at the end of the body.");
            Assert.That(body.Elements<W.Paragraph>().Last().InnerText, Is.EqualTo(DISCLOSURE_TEXT), "The notice ends the body.");
            Assert.That(body.InnerText, Does.Contain(SAMPLE_TEXT), "Everything else stays as the template has it.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void TheNoticeThatAIGeneratedTheContentFollowsATableWhichTakesItsRows()
    {
        using var stream = Create(new TestWordFormTemplateOptions(RowsTable: true));

        var outcome = Fill(stream, "Mars is red.", map => TablePlan(TableIndexOf(map), 0, ["Mars", "Red"]) with { Omitted = [0] }, disclosure: DISCLOSURE);

        using var document = WordprocessingDocument.Open(stream, false);
        var table = document.MainDocumentPart!.Document!.Body!.Elements<W.Table>().Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(table.ElementsAfter().OfType<W.Paragraph>().First().InnerText, Is.EqualTo(DISCLOSURE_TEXT));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void RowsWhichDoNotFitTheTableChangeNothing()
    {
        using var stream = Create(new TestWordFormTemplateOptions(RowsTable: true));
        var before = BodyOf(stream).OuterXml;

        var outcome = Fill(stream, CONTENT, map => TablePlan(TableIndexOf(map), 0, ["Entry", "Note", "Third"]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.TEMPLATE_NOT_SUPPORTED));
            Assert.That(BodyOf(stream).OuterXml, Is.EqualTo(before));
        }
    }

    [Test]
    public void ATableWhosePatternRowMergesCellsChangesNothing()
    {
        using var stream = Create(new TestWordFormTemplateOptions(RowsTable: true));
        ChangeTemplate(stream, body =>
        {
            var cells = body.Descendants<W.TableRow>().First().Elements<W.TableCell>().ToList();
            cells[0].TableCellProperties!.GridSpan = new W.GridSpan { Val = 2 };
            cells[1].Remove();
        });

        var before = BodyOf(stream).OuterXml;

        var outcome = Fill(stream, CONTENT, map => TablePlan(TableIndexOf(map), 0, ["Entry", "Note"]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.TEMPLATE_NOT_SUPPORTED));
            Assert.That(BodyOf(stream).OuterXml, Is.EqualTo(before));
        }
    }

    [Test]
    public async Task TheExportFillsTheTemplate()
    {
        var template = await this.TemplateWithFillingAsync(map => RegionPlan(IndexOf(map, SAMPLE_CHAPTER), LastIndexOf(map, SAMPLE_TEXT), 0, 2) with { Omitted = [1] });
        var targetPath = Path.Join(this.testFolder, "Orbit.docx");

        var result = await WordDocumentFile.CreateAsync(template.Path, targetPath, WordContent.Of(CONTENT), template.Filling, MarkdownWordConverter.HeadingLevelsOf(CONTENT), NullLogger.Instance, CancellationToken.None);

        using var document = WordprocessingDocument.Open(targetPath, false);
        var text = document.MainDocumentPart!.Document!.Body!.InnerText;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(result.OmittedBlocks, Is.EqualTo(new[] { 1 }), "The export tells the user which block of the content the document lacks.");
            Assert.That(text, Does.Contain(SAMPLE_SUBJECT).And.Contain("Phobos").And.Contain(SAMPLE_ENTRY).And.Not.Contain("Close to Earth"));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public async Task AnExportWhoseTemplateChangedSinceItsAnalysisReplacesTheBody()
    {
        var template = await this.TemplateWithFillingAsync(map => RegionPlan(IndexOf(map, SAMPLE_CHAPTER), LastIndexOf(map, SAMPLE_TEXT), 0, 2) with { Omitted = [1] });
        var filling = template.Filling with { Fingerprints = new Dictionary<string, string>() };
        var targetPath = Path.Join(this.testFolder, "Orbit.docx");
        var templateContent = await File.ReadAllBytesAsync(template.Path);

        var result = await WordDocumentFile.CreateAsync(template.Path, targetPath, WordContent.Of(CONTENT), filling, MarkdownWordConverter.HeadingLevelsOf(CONTENT), NullLogger.Instance, CancellationToken.None);

        using var document = WordprocessingDocument.Open(targetPath, false);
        var text = document.MainDocumentPart!.Document!.Body!.InnerText;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Outcome, Is.EqualTo(WordFillOutcome.TEMPLATE_DIFFERS_FROM_ANALYSIS));
            Assert.That(result.OmittedBlocks, Is.Empty, "Without the plan, the document holds the whole content.");
            Assert.That(text, Does.Contain("Phobos").And.Contain("Close to Earth").And.Not.Contain(SAMPLE_ENTRY), "The content replaces the body, as without a plan.");
            Assert.That(await File.ReadAllBytesAsync(template.Path), Is.EqualTo(templateContent), "The template stays as it is.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public async Task AnExportWhoseTemplateGotAParagraphSinceItsPlanReplacesTheBody()
    {
        var template = await this.TemplateWithFillingAsync(map => RegionPlan(IndexOf(map, SAMPLE_CHAPTER), LastIndexOf(map, SAMPLE_TEXT), 0, 2) with { Omitted = [1] });
        await using (var file = File.Open(template.Path, FileMode.Open, FileAccess.ReadWrite))
        using (var changed = WordprocessingDocument.Open(file, true))
        {
            var heading = changed.MainDocumentPart!.Document!.Body!.Elements<W.Paragraph>().First(paragraph => paragraph.InnerText == SAMPLE_CHAPTER);
            heading.InsertAfterSelf(new W.Paragraph(new W.Run(new W.Text("A paragraph which somebody added meanwhile."))));
        }

        var targetPath = Path.Join(this.testFolder, "Orbit.docx");
        var result = await WordDocumentFile.CreateAsync(template.Path, targetPath, WordContent.Of(CONTENT), template.Filling, MarkdownWordConverter.HeadingLevelsOf(CONTENT), NullLogger.Instance, CancellationToken.None);

        using var document = WordprocessingDocument.Open(targetPath, false);
        var text = document.MainDocumentPart!.Document!.Body!.InnerText;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(FingerprintsOf(template.Path), Is.EqualTo(template.Filling.Fingerprints), "No slot changed, so only the file tells that the plan no longer fits.");
            Assert.That(result.Outcome, Is.EqualTo(WordFillOutcome.TEMPLATE_DIFFERS_FROM_ANALYSIS));
            Assert.That(text, Does.Contain("Phobos").And.Contain("Close to Earth").And.Not.Contain(SAMPLE_TEXT), "The content replaces the body, as without a plan, rather than a region one block off, which would keep the last sample paragraph.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    /// <summary>
    /// Writes the template of forms into the test folder and plans its filling, for this very file.
    /// </summary>
    private async Task<TemplateFile> TemplateWithFillingAsync(Func<WordTemplateMap, WordFillPlan> planOf)
    {
        var templatePath = Path.Join(this.testFolder, "Template.docx");
        using (var stream = Create())
            await File.WriteAllBytesAsync(templatePath, stream.ToArray());

        var fileHash = await FileContentHash.ComputeAsync(templatePath, CancellationToken.None);
        await using var file = File.Open(templatePath, FileMode.Open, FileAccess.ReadWrite);
        using var document = WordprocessingDocument.Open(file, true, new OpenSettings { AutoSave = false });
        var reading = WordTemplateOutlineReader.Read(document);
        return new TemplateFile(templatePath, new WordTemplateFilling(planOf(reading.Map), reading.Map.Fingerprints, UnfilledFieldsBehavior.KEEP_SAMPLE, US_ENGLISH, fileHash));
    }

    /// <summary>
    /// Reads the fingerprints of the slots of a template file.
    /// </summary>
    private static IReadOnlyDictionary<string, string> FingerprintsOf(string templatePath)
    {
        using var document = WordprocessingDocument.Open(templatePath, false);
        return WordTemplateOutlineReader.Read(document).Map.Fingerprints;
    }

    [Test]
    public void ARegionWhichEndsItsPageLetsItsContentEndThePage()
    {
        using var stream = Create(new TestWordFormTemplateOptions(ReportPages: true));

        // The region is the page kept free, whose last paragraph breaks the page before the table of contents:
        var outcome = Fill(stream, CONTENT, map => RegionPlan(ContentsIndexOf(map) - EMPTY_PAGE_PARAGRAPHS, ContentsIndexOf(map) - 1, 0, 1, 2));

        using var document = WordprocessingDocument.Open(stream, false);
        var body = document.MainDocumentPart!.Document!.Body!;
        var lastNewParagraph = body.Elements<W.SdtBlock>().Single().ElementsBefore().OfType<W.Paragraph>().Last();
        var heading = body.Elements<W.Paragraph>().Single(paragraph => paragraph.InnerText == "Orbit");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(lastNewParagraph.InnerText, Is.EqualTo("Deimos"));
            Assert.That(lastNewParagraph.Elements<W.Run>().Last().GetFirstChild<W.Break>()?.Type?.Value, Is.EqualTo(W.BreakValues.Page), "The table of contents still starts on a page of its own.");
            Assert.That(heading.ParagraphProperties?.PageBreakBefore.IsOn is true, Is.False, "The page before the region ends with a paragraph of its own.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ARegionWhichStartsWithAPageBreakLetsItsContentStartANewPage(bool fromThePageBreak)
    {
        using var stream = Create(new TestWordFormTemplateOptions(ReportPages: true));
        var outcome = Fill(stream, CONTENT, map => RegionPlan(IndexOf(map, SAMPLE_CHAPTER) - (fromThePageBreak ? 1 : 0), LastIndexOf(map, SAMPLE_TEXT), 0, 1, 2));

        using var document = WordprocessingDocument.Open(stream, false);
        var body = document.MainDocumentPart!.Document!.Body!;
        var heading = body.Elements<W.Paragraph>().Single(paragraph => paragraph.InnerText == "Orbit");
        var pageBreaks = body.Descendants<W.Break>().Count(pageBreak => pageBreak.Type?.Value == W.BreakValues.Page);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(heading.ParagraphProperties?.PageBreakBefore.IsOn is true, Is.EqualTo(fromThePageBreak), "Only a region which starts with the page break makes its content start a new page itself.");
            Assert.That(pageBreaks, Is.EqualTo(fromThePageBreak ? 2 : 3), "The breaks around the region stay, and its content ends no page, as its last text ends none.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ContentWhichStartsWithATableStartsANewPageAsWell()
    {
        using var stream = Create(new TestWordFormTemplateOptions(ReportPages: true));
        var outcome = Fill(stream, "| Moon | Planet |\n|---|---|\n| Phobos | Mars |\n\nClose to Mars.", map => RegionPlan(IndexOf(map, SAMPLE_CHAPTER) - 1, LastIndexOf(map, SAMPLE_TEXT), 0, 1));

        using var document = WordprocessingDocument.Open(stream, false);
        var body = document.MainDocumentPart!.Document!.Body!;
        var beforeTable = body.Elements<W.Table>().Single().ElementsBefore().OfType<W.Paragraph>().Last();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(beforeTable.InnerText, Is.Empty);
            Assert.That(beforeTable.Descendants<W.Break>().Single().Type?.Value, Is.EqualTo(W.BreakValues.Page), "A paragraph which holds only the page break comes before the table.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void AFilledTemplateKeepsTheListsWhichWordGeneratesWithoutTheirEntries()
    {
        using var stream = Create(new TestWordFormTemplateOptions(ReportPages: true));
        var outcome = Fill(stream, CONTENT, map => RegionPlan(IndexOf(map, SAMPLE_CHAPTER), LastIndexOf(map, SAMPLE_TEXT), 0, 1, 2));

        using var document = WordprocessingDocument.Open(stream, false);
        var body = document.MainDocumentPart!.Document!.Body!;
        var instructions = body.Descendants<W.FieldCode>().Select(code => code.Text.Trim()).ToList();
        var marks = body.Descendants<W.FieldChar>().Select(mark => mark.FieldCharType?.Value).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(instructions.Count(instruction => instruction.StartsWith("INDEX", StringComparison.Ordinal)), Is.EqualTo(1), "The index keeps its field.");
            Assert.That(instructions.Count(instruction => instruction.StartsWith("TOC", StringComparison.Ordinal)), Is.EqualTo(2), "The table of contents and the list of figures keep their fields.");
            Assert.That(body.InnerText, Does.Not.Contain(INDEX_ENTRY).And.Not.Contain(LAST_INDEX_ENTRY), "The index names no term of the sample text.");
            Assert.That(body.InnerText, Does.Not.Contain(FIGURES_ENTRY).And.Not.Contain(LAST_CONTENTS_ENTRY), "Neither the list of figures nor the table of contents names what the sample text holds.");
            Assert.That(marks.Count(mark => mark == W.FieldCharValues.End), Is.EqualTo(marks.Count(mark => mark == W.FieldCharValues.Begin)), "Every field still ends.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void AnIndexInASectionOfItsOwnKeepsItsSectionAndHasWordFillItAnew()
    {
        using var stream = Create(new TestWordFormTemplateOptions(ReportPages: true));
        ChangeTemplate(stream, body =>
        {
            // Only the index remains of the lists, in a section of two columns which ends within its result, as Word places one:
            foreach (var code in body.Descendants<W.FieldCode>().Where(code => code.Text.TrimStart().StartsWith("TOC", StringComparison.Ordinal)).ToList())
                code.Ancestors().First(ancestor => ancestor.Parent is W.Body).Remove();

            body.Descendants<W.FieldCode>().Single(code => code.Text.Contains("INDEX", StringComparison.Ordinal)).Ancestors<W.Paragraph>().First().InsertAfterSelf(new W.Paragraph(
                new W.ParagraphProperties(new W.SectionProperties(new W.SectionType { Val = W.SectionMarkValues.Continuous }, TestWordTemplate.PageSize(), new W.Columns { ColumnCount = 2 })),
                new W.Run(new W.Text(THIRD_INDEX_ENTRY))));
        });

        var outcome = Fill(stream, CONTENT, map => RegionPlan(IndexOf(map, SAMPLE_CHAPTER), LastIndexOf(map, SAMPLE_TEXT), 0, 1, 2));

        using var document = WordprocessingDocument.Open(stream, false);
        var mainPart = document.MainDocumentPart!;
        var body = mainPart.Document!.Body!;
        var endOfIndexSection = body.Descendants<W.Columns>().SingleOrDefault(columns => columns.ColumnCount?.Value == 2)?.Ancestors<W.Paragraph>().SingleOrDefault();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(endOfIndexSection?.InnerText, Is.EqualTo(string.Empty), "The paragraph which ends the section of the index stays, without its entry.");
            Assert.That(body.InnerText, Does.Not.Contain(INDEX_ENTRY).And.Not.Contain(THIRD_INDEX_ENTRY).And.Not.Contain(LAST_INDEX_ENTRY));
            Assert.That(mainPart.DocumentSettingsPart?.Settings?.GetFirstChild<W.UpdateFieldsOnOpen>(), Is.Not.Null, "Word fills the index anew when it opens the document.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    private static int ContentsIndexOf(WordTemplateMap map) => map.Blocks.ToList().FindIndex(block => block is W.SdtBlock);

    private static WordFillOutcome Fill(MemoryStream stream, string markdown, Func<WordTemplateMap, WordFillPlan> planOf, Func<IReadOnlyDictionary<string, string>, IReadOnlyDictionary<string, string>>? changeFingerprints = null, string disclosure = "") =>
        Fill(stream, markdown, (map, _) => planOf(map), changeFingerprints, disclosure);

    /// <summary>
    /// Reads the template, plans its filling, and fills it, with the notice that AI generated the content when one is given.
    /// </summary>
    private static WordFillOutcome Fill(MemoryStream stream, string markdown, Func<WordTemplateMap, WordTemplateOutline, WordFillPlan> planOf, Func<IReadOnlyDictionary<string, string>, IReadOnlyDictionary<string, string>>? changeFingerprints = null, string disclosure = "")
    {
        WordTemplateFilling filling;
        using (var document = WordprocessingDocument.Open(stream, true, new OpenSettings { AutoSave = false }))
        {
            var reading = WordTemplateOutlineReader.Read(document);
            var fingerprints = reading.Map.Fingerprints;
            filling = new WordTemplateFilling(planOf(reading.Map, reading.Outline), changeFingerprints?.Invoke(fingerprints) ?? fingerprints, UnfilledFieldsBehavior.KEEP_SAMPLE, US_ENGLISH);
        }

        stream.Position = 0;
        var outcome = WordTemplateFiller.Fill(stream, WordContent.Of(markdown, disclosure), filling, MarkdownWordConverter.HeadingLevelsOf(markdown), NullLogger.Instance, TestWordFormulas.Of("a", "b", "c")).Outcome;
        stream.Position = 0;
        return outcome;
    }

    private static WordFillPlan RegionPlan(int firstBlock, int lastBlock, params int[] contentBlocks) => RewrittenRegionPlan(firstBlock, lastBlock, [], [..contentBlocks.Select(WordBlockReference.OfContent)]);

    /// <summary>
    /// Plans a region which takes blocks of the content and blocks the AI task wrote anew.
    /// </summary>
    private static WordFillPlan RewrittenRegionPlan(int firstBlock, int lastBlock, IReadOnlyList<string> rewritten, params WordBlockReference[] blocks) => new(
        new Dictionary<string, WordSlotFill>(),
        new Dictionary<string, WordRegionFill> { ["R1"] = new(firstBlock, lastBlock, blocks, null) },
        [],
        rewritten);

    private static WordFillPlan ColumnsPlan(int firstBlock, int lastBlock, params string[][] rows) => CellsPlan(firstBlock, lastBlock, 0, WrittenRows(rows));

    /// <summary>
    /// Plans a region which is a table and takes the rows below those which stay.
    /// </summary>
    private static WordFillPlan TablePlan(int block, int keptRows, params string[][] rows) => CellsPlan(block, block, keptRows, WrittenRows(rows));

    /// <summary>
    /// Plans a region which is a table and takes the rows between those which stay at its top and those which stay at its end.
    /// </summary>
    private static WordFillPlan TablePlanWithLastRows(int block, int keptRows, int keptLastRows, params string[][] rows) => new(
        new Dictionary<string, WordSlotFill>(),
        new Dictionary<string, WordRegionFill> { ["R1"] = new(block, block, [], WrittenRows(rows), keptRows, keptLastRows) },
        [],
        []);

    /// <summary>
    /// Plans a region of aligned columns whose cells take blocks of the content as well as Markdown of the AI task.
    /// </summary>
    private static WordFillPlan CellsPlan(int firstBlock, int lastBlock, int keptRows, params WordCellFill[][] rows) => new(
        new Dictionary<string, WordSlotFill>(),
        new Dictionary<string, WordRegionFill> { ["R1"] = new(firstBlock, lastBlock, [], rows, keptRows) },
        [],
        []);

    private static WordCellFill[][] WrittenRows(string[][] rows) => rows.Select(row => row.Select(cell => new WordCellFill([], cell)).ToArray()).ToArray();

    private static WordCellFill BlocksCell(params int[] contentBlocks) => new([..contentBlocks.Select(WordBlockReference.OfContent)], string.Empty);

    /// <summary>
    /// Returns the texts of the paragraphs of a cell which hold any, separated by "|".
    /// </summary>
    private static string TextOfCell(W.TableCell cell) => string.Join('|', cell.Elements<W.Paragraph>().Select(paragraph => paragraph.InnerText).Where(text => text.Length > 0));

    private static WordFillPlan SlotPlan(params SlotContent[] slots) => new(
        slots.ToDictionary(slot => slot.Id, slot => new WordSlotFill(string.Empty, null, null, [..slot.ContentBlocks.Select(WordBlockReference.OfContent)])),
        new Dictionary<string, WordRegionFill>(),
        [],
        []);

    private static int IndexOf(WordTemplateMap map, string text) => map.Blocks.ToList().FindIndex(block => block.InnerText == text);

    private static int LastIndexOf(WordTemplateMap map, string text) => map.Blocks.ToList().FindLastIndex(block => block.InnerText == text);

    private static int TableIndexOf(WordTemplateMap map) => map.Blocks.ToList().FindIndex(block => block is W.Table);

    /// <summary>
    /// Adds two footnotes to the template: one to the subject line, which stays, and one to the sample chapter.
    /// </summary>
    private static void AddNotes(MemoryStream stream)
    {
        using (var document = WordprocessingDocument.Open(stream, true))
        {
            var mainPart = document.MainDocumentPart!;
            mainPart.AddNewPart<FootnotesPart>().Footnotes = new W.Footnotes(
                new W.Footnote(new W.Paragraph(new W.Run(new W.SeparatorMark()))) { Type = W.FootnoteEndnoteValues.Separator, Id = -1 },
                new W.Footnote(new W.Paragraph(new W.Run(new W.ContinuationSeparatorMark()))) { Type = W.FootnoteEndnoteValues.ContinuationSeparator, Id = 0 },
                new W.Footnote(new W.Paragraph(new W.Run(new W.Text(KEPT_NOTE)))) { Id = 1 },
                new W.Footnote(new W.Paragraph(new W.Run(new W.Text(SAMPLE_NOTE_OF_THE_CHAPTER)))) { Id = 2 });

            var body = mainPart.Document!.Body!;
            body.Elements<W.Paragraph>().First().Append(new W.Run(new W.FootnoteReference { Id = 1 }));
            body.Elements<W.Paragraph>().First(paragraph => paragraph.InnerText == SAMPLE_TEXT).Append(new W.Run(new W.FootnoteReference { Id = 2 }));
        }

        stream.Position = 0;
    }

    /// <summary>
    /// Makes the first heading of the template number its chapters, e.g., 1., 2., and so on.
    /// </summary>
    private static void NumberTheChapters(MemoryStream stream)
    {
        using (var document = WordprocessingDocument.Open(stream, true))
        {
            var mainPart = document.MainDocumentPart!;
            mainPart.AddNewPart<NumberingDefinitionsPart>().Numbering = new W.Numbering(
                new W.AbstractNum(new W.Level(new W.NumberingFormat { Val = W.NumberFormatValues.Decimal }, new W.LevelText { Val = "%1." }) { LevelIndex = 0 }) { AbstractNumberId = 1 },
                new W.NumberingInstance(new W.AbstractNumId { Val = 1 }) { NumberID = 1 });

            var heading = mainPart.StyleDefinitionsPart!.Styles!.Elements<W.Style>().Single(style => style.StyleId?.Value == HEADING_1_STYLE_ID);
            heading.StyleParagraphProperties!.NumberingProperties = new W.NumberingProperties { NumberingId = new W.NumberingId { Val = 1 } };
        }

        stream.Position = 0;
    }

    /// <summary>
    /// Returns a run with a text box which stands at a place of the page, wherever the paragraph which anchors it goes.
    /// </summary>
    private static W.Run ShapeOnThePage(uint id) => new(new W.Drawing(TestWordTemplate.AnchorOf(id, "Margin note",
        TestWordTemplate.HorizontalOf(DW.HorizontalRelativePositionValues.Page, 360000), TestWordTemplate.VerticalOf(DW.VerticalRelativePositionValues.Page, 360000),
        720000, 360000, false, new DW.WrapNone(), TestWordTemplate.TextBoxGraphicOf(720000, 360000, new W.Paragraph()))));

    private static void ChangeTemplate(MemoryStream stream, Action<W.Body> change)
    {
        using (var document = WordprocessingDocument.Open(stream, true))
            change(document.MainDocumentPart!.Document!.Body!);

        stream.Position = 0;
    }

    private static W.Body BodyOf(MemoryStream stream)
    {
        using var document = WordprocessingDocument.Open(stream, false);
        var body = (W.Body)document.MainDocumentPart!.Document!.Body!.CloneNode(true);
        stream.Position = 0;
        return body;
    }

    /// <summary>
    /// Returns the text between the start and the end of a bookmark of the body.
    /// </summary>
    private static string TextWithin(WordprocessingDocument document, string bookmark)
    {
        var body = document.MainDocumentPart!.Document!.Body!;
        var start = body.Descendants<W.BookmarkStart>().Single(candidate => candidate.Name?.Value == bookmark);
        var end = body.Descendants<W.BookmarkEnd>().Single(candidate => candidate.Id?.Value == start.Id?.Value);
        return string.Concat(body.Descendants().SkipWhile(element => element != start).TakeWhile(element => element != end).OfType<W.Text>().Select(text => text.Text));
    }

    /// <summary>
    /// Returns what is wrong with the bookmarks of the body, which the validator does not check: every start needs
    /// exactly one end, and no ID may be used twice.
    /// </summary>
    private static List<string> BookmarkIssuesOf(WordprocessingDocument document)
    {
        var body = document.MainDocumentPart!.Document!.Body!;
        var starts = body.Descendants<W.BookmarkStart>().Select(start => start.Id?.Value).ToList();
        var ends = body.Descendants<W.BookmarkEnd>().Select(end => end.Id?.Value).ToList();
        return starts.Where(id => ends.Count(end => end == id) != 1).Select(id => $"The bookmark {id} has no single end.")
            .Concat(starts.GroupBy(id => id).Where(group => group.Count() > 1).Select(group => $"The bookmark ID {group.Key} is used twice."))
            .ToList();
    }

    private static List<string> ValidationErrorsOf(WordprocessingDocument document) => new OpenXmlValidator(FileFormatVersions.Office2019)
        .Validate(document)
        .Select(error => $"{error.Part?.Uri} {error.Path?.XPath}: {error.Description}")
        .ToList();

    /// <summary>
    /// The blocks of the content which a test places into a slot.
    /// </summary>
    private sealed record SlotContent(string Id, int[] ContentBlocks);

    /// <summary>
    /// A template in the test folder, with the plan of its filling.
    /// </summary>
    private sealed record TemplateFile(string Path, WordTemplateFilling Filling);
}