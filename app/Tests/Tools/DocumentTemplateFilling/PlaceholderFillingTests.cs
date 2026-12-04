using System.Globalization;

using AIStudio.AIOperations.DocumentTemplateFilling;
using AIStudio.Chat;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools.Word;
using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.Word;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;

using Microsoft.Extensions.Logging.Abstractions;

using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using W = DocumentFormat.OpenXml.Wordprocessing;

using static AIStudio.Tests.Tools.Word.TestWordFormTemplate;

namespace AIStudio.Tests.Tools.DocumentTemplateFilling;

/// <summary>
/// Checks how an export fills the placeholders of a Word template: from the answer of the AI task, through its check,
/// to the document.
/// </summary>
[TestFixture]
public sealed class PlaceholderFillingTests
{
    private const string SENTENCE = "The team agreed on the plan: ä ß € é ø ş ł ж 日本 한.";

    private const string MARKDOWN = $"## Plan\n\n{SENTENCE}\n\nHere are your minutes:";

    private static readonly CultureInfo US_ENGLISH = CultureInfo.GetCultureInfo("en-US");
    private static readonly DateOnly MEETING_DATE = new(2026, 12, 3);

    [Test]
    public void ThePlaceholdersTakeTheirValuesWithTheLookOfTheTemplate()
    {
        using var stream = Fill(Answer(), UnfilledFieldsBehavior.HIGHLIGHT_SAMPLE);
        using var document = WordprocessingDocument.Open(stream, false);
        var mainPart = document.MainDocumentPart!;
        var body = mainPart.Document!.Body!;
        var paragraphs = body.Descendants<W.Paragraph>().Select(paragraph => paragraph.InnerText).ToList();
        var date = WordDates.LongDateOf(MEETING_DATE, US_ENGLISH);
        var dateRun = body.Descendants<W.Run>().First(run => run.InnerText == date);
        var unfilled = body.Descendants<W.Run>().Single(run => run.InnerText == "{{meeting.nextDate}}");
        var headers = mainPart.HeaderParts.SelectMany(part => part.Header!.Descendants<W.Paragraph>()).Select(paragraph => paragraph.InnerText).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(paragraphs, Does.Contain($"{MEETING_TEXT}{date} from {new TimeOnly(14, 30).ToString("t", US_ENGLISH)} to {new TimeOnly(15, 0).ToString("t", US_ENGLISH)}"), "A placeholder split into runs becomes one value.");
            Assert.That(dateRun.RunProperties?.Bold, Is.Null, "The value takes the look of the run where its placeholder starts.");
            Assert.That(paragraphs, Does.Contain("Participants: Ms. Example, Mr. Sample"), "A list within a sentence is separated by commas.");
            Assert.That(paragraphs, Does.Contain("Plan").And.Contain("The team agreed on the plan: ä ß € é ø ş ł ж 日本 한."));
            Assert.That(paragraphs, Does.Not.Contain("{{content}}").And.Not.Contain("Here are your minutes:"));
            Assert.That(body.Descendants<W.FieldCode>().Select(code => code.Text), Has.One.Contains("TOC"), "The placeholder of the table of contents becomes its field.");
            Assert.That(mainPart.DocumentSettingsPart?.Settings?.GetFirstChild<W.UpdateFieldsOnOpen>(), Is.Not.Null, "Word fills the table of contents when it opens the document.");
            Assert.That(unfilled.RunProperties?.Highlight?.Val?.Value, Is.EqualTo(W.HighlightColorValues.Yellow), "An unfilled placeholder stays marked in yellow.");
            Assert.That(paragraphs, Does.Contain("Typo: {{meeting.dat}}"), "A name the catalog does not know stays as it is.");
            Assert.That(headers, Does.Contain($"{MINUTES_HEADER_TEXT}12").And.Contain(date), "The date of the header takes the same value as that of the text.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void EachEntryFillsACopyOfItsRow()
    {
        using var stream = Fill(AgendaAnswer(), UnfilledFieldsBehavior.HIGHLIGHT_SAMPLE);
        using var document = WordprocessingDocument.Open(stream, false);
        var table = document.MainDocumentPart!.Document!.Body!.Elements<W.Table>().Single(candidate => candidate.InnerText.StartsWith(AGENDA_TOPIC_LABEL, StringComparison.Ordinal));
        var rows = table.Elements<W.TableRow>().ToList();
        var firstCell = rows[1].Elements<W.TableCell>().First();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(rows.Select(row => string.Join('|', row.Elements<W.TableCell>().Select(cell => cell.InnerText))), Is.EqualTo(new[] { $"{AGENDA_TOPIC_LABEL}|{AGENDA_ACTIONS_LABEL}", "BudgetPlanThe team agreed on the plan: ä ß € é ø ş ł ж 日本 한.|Ms. Example sends the plan", "Rollout|", $"{NEXT_MEETING_LABEL}|{{{{meeting.nextDate}}}}" }), "The row which names the columns and the row below the entries stay; a field an entry leaves out stays empty.");
            Assert.That(firstCell.Descendants<W.Run>().First(run => run.InnerText == "Budget").RunProperties?.Bold, Is.Not.Null, "A value takes the look of its placeholder in the row.");
            Assert.That(firstCell.Elements<W.Paragraph>().Select(paragraph => paragraph.InnerText), Is.EqualTo(new[] { "Budget", "Plan", "The team agreed on the plan: ä ß € é ø ş ł ж 日本 한." }), "The blocks of the content become paragraphs of the cell.");
            Assert.That(table.InnerText, Does.Not.Contain("agendaItem"));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void TheRowsOfATableWithinAGroupRepeatAsWell()
    {
        using var stream = Fill(AgendaAnswer(), UnfilledFieldsBehavior.HIGHLIGHT_SAMPLE, body => GroupOf(AgendaRowOf(body).Parent!), "**Written by AI.**");
        using var document = WordprocessingDocument.Open(stream, false);
        var group = GroupIn(document);
        var rows = group.Descendants<W.TableRow>().Select(row => string.Join('|', row.Elements<W.TableCell>().Select(cell => cell.InnerText))).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(rows, Is.EqualTo(new[] { $"{AGENDA_TOPIC_LABEL}|{AGENDA_ACTIONS_LABEL}", "BudgetPlanThe team agreed on the plan: ä ß € é ø ş ł ж 日本 한.|Ms. Example sends the plan", "Rollout|", $"{NEXT_MEETING_LABEL}|{{{{meeting.nextDate}}}}" }), "The table within the content control which groups it takes a row per entry.");
            Assert.That(group.ElementsAfter().OfType<W.Paragraph>().First().InnerText, Is.EqualTo("Written by AI."), "The notice follows the content control rather than going into it, where nobody could change it.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void AGroupWhoseTableLosesItsLastRowGoesWithIt()
    {
        using var stream = Fill(Answer(), UnfilledFieldsBehavior.KEEP_SAMPLE, body =>
        {
            var row = AgendaRowOf(body);
            foreach (var other in row.ElementsBefore().Concat(row.ElementsAfter()).OfType<W.TableRow>().ToList())
                other.Remove();

            GroupOf(row.Parent!);
        });

        using var document = WordprocessingDocument.Open(stream, false);
        var body = document.MainDocumentPart!.Document!.Body!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(body.Descendants<W.SdtContentGroup>(), Is.Empty, "A content control which only held the table goes with it.");
            Assert.That(body.InnerText, Does.Not.Contain("agendaItem"));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void TheDrawingsOfTheCopiesOfARowGetIDsOfTheirOwn()
    {
        const string MARK = "Mark of an entry";
        const string WORD_2010_DRAWING_NAMESPACE = "http://schemas.microsoft.com/office/word/2010/wordprocessingDrawing";
        using var stream = Fill(AgendaAnswer(), UnfilledFieldsBehavior.HIGHLIGHT_SAMPLE, body =>
        {
            // A small text box floats next to the actions of every entry, as Word gives it IDs of its own:
            var anchor = TestWordTemplate.AnchorOf(90U, MARK, TestWordTemplate.HorizontalOf(DW.HorizontalRelativePositionValues.Column, 0), TestWordTemplate.VerticalOf(DW.VerticalRelativePositionValues.Paragraph, 0), 300_000, 300_000, false, new DW.WrapSquare { WrapText = DW.WrapTextValues.BothSides }, TestWordTemplate.TextBoxGraphicOf(300_000, 300_000, Paragraph("!")));
            anchor.SetAttribute(new OpenXmlAttribute("wp14", "anchorId", WORD_2010_DRAWING_NAMESPACE, "1A2B3C4D"));
            AgendaRowOf(body).Elements<W.TableCell>().Last().Append(new W.Paragraph(new W.Run(new W.Drawing(anchor))));
        });

        using var document = WordprocessingDocument.Open(stream, false);
        var mainPart = document.MainDocumentPart!;
        var roots = new List<OpenXmlElement> { mainPart.Document! };
        roots.AddRange(mainPart.HeaderParts.Select(part => part.Header!));
        roots.AddRange(mainPart.FooterParts.Select(part => part.Footer!));
        var ids = roots.SelectMany(root => root.Descendants<DW.DocProperties>()).Select(properties => properties.Id?.Value).ToList();
        var marks = AgendaTableOf(document).Descendants<DW.Anchor>().Where(drawing => drawing.GetFirstChild<DW.DocProperties>()?.Name?.Value == MARK).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(marks, Has.Count.EqualTo(2), "Each entry repeats the text box of its row.");
            Assert.That(ids, Is.Unique, "No two drawings of the document share an ID.");
            Assert.That(marks.SelectMany(drawing => drawing.GetAttributes()).Where(attribute => attribute.NamespaceUri == WORD_2010_DRAWING_NAMESPACE), Is.Empty, "A copy repeats no ID which Word gives a drawing for its own use.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ASecondFieldOfTheSameBlocksStaysAsTheCheckReportsIt()
    {
        using var stream = Fill(AgendaAnswer(), UnfilledFieldsBehavior.HIGHLIGHT_SAMPLE, body => AgendaRowOf(body).Elements<W.TableCell>().First().Append(Paragraph("{{agendaItem.content}}")));
        using var document = WordprocessingDocument.Open(stream, false);
        var table = AgendaTableOf(document);
        var entries = table.Elements<W.TableRow>().Skip(1).Take(2).Select(row => row.Elements<W.TableCell>().First().Elements<W.Paragraph>().Select(paragraph => paragraph.InnerText).ToList()).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(table.InnerText.Split(SENTENCE).Length - 1, Is.EqualTo(1), "The blocks of an entry go into the first field only.");
            Assert.That(entries, Has.All.Contains("{{agendaItem.content}}"), "The check reports the second field, which stays in every copy of the row.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void AFieldOfAnotherCollectionStaysAsTheCheckReportsIt()
    {
        using var stream = Fill(AgendaAnswer(), UnfilledFieldsBehavior.HIGHLIGHT_SAMPLE, body => AgendaRowOf(body).Elements<W.TableCell>().Last().Append(Paragraph("{{actionItem.task}}")));
        using var document = WordprocessingDocument.Open(stream, false);
        var actions = AgendaTableOf(document).Elements<W.TableRow>().Skip(1).Take(2).Select(row => row.Elements<W.TableCell>().Last().Elements<W.Paragraph>().Select(paragraph => paragraph.InnerText).ToList()).ToList();
        Assert.That(actions, Is.EqualTo(new[] { new[] { "Ms. Example sends the plan", "{{actionItem.task}}" }, new[] { string.Empty, "{{actionItem.task}}" } }), "The fields of the collection of the row take the entry; the check reports the other one, which stays.");
    }

    [Test]
    public void AFieldWhoseParagraphAValueChangedCountsAmongThePlacesTheDocumentLacks()
    {
        var answer = AgendaAnswer();
        answer.Values!.Add(new FilledSlotAnswer { Slot = "meeting.location", Value = "{{agendaItem.presenter}}" });
        var filled = Filled(answer, UnfilledFieldsBehavior.HIGHLIGHT_SAMPLE, body => AgendaRowOf(body).Descendants<W.Paragraph>().First().PrependChild(new W.Run(new W.Text("{{meeting.location}} ") { Space = SpaceProcessingModeValues.Preserve })));
        using var stream = filled.Stream;
        using var document = WordprocessingDocument.Open(stream, false);
        var titles = AgendaTableOf(document).Elements<W.TableRow>().Skip(1).Take(2).Select(row => row.Descendants<W.Paragraph>().First().InnerText).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(filled.Result.UnwrittenPlaces, Is.EqualTo(new[] { "{{agendaItem.title}}" }), "A value which looks like a field moved the fields of its paragraph.");
            Assert.That(titles, Has.All.EqualTo("{{agendaItem.presenter}} {{agendaItem.title}}"), "The paragraph keeps its fields rather than filling the wrong one.");
        }
    }

    [Test]
    public void TheNoticeThatAIGeneratedTheContentFollowsTheRowsOfItsEntriesWithoutAnotherPlace()
    {
        // The check of the answer would refuse it, were the notice a block which the answer neither places nor leaves out:
        using var stream = Fill(AgendaAnswer(), UnfilledFieldsBehavior.HIGHLIGHT_SAMPLE, disclosure: "**Written by AI.**");
        using var document = WordprocessingDocument.Open(stream, false);
        var table = document.MainDocumentPart!.Document!.Body!.Elements<W.Table>().Single(candidate => candidate.InnerText.StartsWith(AGENDA_TOPIC_LABEL, StringComparison.Ordinal));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(table.ElementsAfter().OfType<W.Paragraph>().First().InnerText, Is.EqualTo("Written by AI."));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ACollectionWithoutEntriesRemovesItsRow()
    {
        using var stream = Fill(Answer(), UnfilledFieldsBehavior.KEEP_SAMPLE);
        using var document = WordprocessingDocument.Open(stream, false);
        var table = document.MainDocumentPart!.Document!.Body!.Elements<W.Table>().Single(candidate => candidate.InnerText.StartsWith(AGENDA_TOPIC_LABEL, StringComparison.Ordinal));
        Assert.That(table.Elements<W.TableRow>().Select(row => row.InnerText), Is.EqualTo(new[] { $"{AGENDA_TOPIC_LABEL}{AGENDA_ACTIONS_LABEL}", $"{NEXT_MEETING_LABEL}{{{{meeting.nextDate}}}}" }));
    }

    [TestCase(UnfilledFieldsBehavior.CLEAR, "")]
    [TestCase(UnfilledFieldsBehavior.KEEP_SAMPLE, "{{meeting.nextDate}}")]
    public void AnUnfilledPlaceholderFollowsTheSetting(UnfilledFieldsBehavior unfilledFields, string expected)
    {
        using var stream = Fill(Answer(), unfilledFields);
        using var document = WordprocessingDocument.Open(stream, false);
        var row = document.MainDocumentPart!.Document!.Body!.Descendants<W.TableRow>().Single(candidate => candidate.InnerText.StartsWith(NEXT_MEETING_LABEL, StringComparison.Ordinal));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.Elements<W.TableCell>().Last().InnerText, Is.EqualTo(expected));
            Assert.That(row.Descendants<W.Highlight>(), Is.Empty);
        }
    }

    [Test]
    public void AListAloneInItsParagraphTakesALinePerEntry()
    {
        var answer = Answer();
        answer.Values!.Add(new FilledSlotAnswer { Slot = "meeting.guests", Value = "Ms. Example\nMr. Sample" });
        using var stream = Fill(answer, UnfilledFieldsBehavior.KEEP_SAMPLE, body => body.InsertAt(new W.Paragraph(new W.Run(new W.Text("{{meeting.guests}}"))), 0));
        using var document = WordprocessingDocument.Open(stream, false);
        var paragraph = document.MainDocumentPart!.Document!.Body!.Elements<W.Paragraph>().First();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(paragraph.InnerText, Is.EqualTo("Ms. ExampleMr. Sample"));
            Assert.That(paragraph.Descendants<W.Break>().Count(), Is.EqualTo(1));
        }
    }

    [Test]
    public void APlaceholderOfTheContentFillsItsTextBox()
    {
        var answer = Answer();
        answer.Values!.Add(new FilledSlotAnswer { Slot = "summary", Blocks = ["C3"] });
        answer.Omitted = [];

        var textBox = TextBoxOf(40, "Summary", 1500, 3000, 4000, 2000, true, new W.Paragraph(new W.Run(new W.Text("{{summary}}"))));
        using var stream = Fill(answer, UnfilledFieldsBehavior.KEEP_SAMPLE, body => body.InsertAt(new W.Paragraph(new W.Run(textBox)), 0));
        using var document = WordprocessingDocument.Open(stream, false);
        var body = document.MainDocumentPart!.Document!.Body!;
        var shape = body.Descendants<AlternateContent>().Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(shape.Descendants<W.TextBoxContent>().Single().Elements<W.Paragraph>().Select(paragraph => paragraph.InnerText), Is.EqualTo(new[] { "Here are your minutes:" }));
            Assert.That(shape.GetFirstChild<AlternateContentFallback>(), Is.Null, "The copy in the older markup of shapes would still show the placeholder.");
            Assert.That(body.Descendants<W.Paragraph>().Select(paragraph => paragraph.InnerText), Does.Contain("The team agreed on the plan: ä ß € é ø ş ł ж 日本 한."));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void APlaceholderOfTheContentFillsItsRichTextControl()
    {
        using var stream = Fill(Answer(), UnfilledFieldsBehavior.KEEP_SAMPLE, body =>
        {
            // Word shows the text a control shows as its placeholder in gray, and replaces it as a whole once somebody types:
            var content = body.Elements<W.Paragraph>().Single(paragraph => paragraph.InnerText == " {{content}} ");
            content.InsertBeforeSelf(new W.SdtBlock(new W.SdtProperties(new W.SdtAlias { Val = "Text" }, new W.ShowingPlaceholder()), new W.SdtContentBlock(content.CloneNode(true))));
            content.Remove();
        });

        using var document = WordprocessingDocument.Open(stream, false);
        var control = document.MainDocumentPart!.Document!.Body!.Elements<W.SdtBlock>().Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(control.SdtContentBlock!.Descendants<W.Paragraph>().Select(paragraph => paragraph.InnerText), Does.Contain("The team agreed on the plan: ä ß € é ø ş ł ж 日本 한."));
            Assert.That(control.SdtProperties!.GetFirstChild<W.ShowingPlaceholder>(), Is.Null, "The control shows the content, not its placeholder.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [TestCase(UnfilledFieldsBehavior.KEEP_SAMPLE, true, false)]
    [TestCase(UnfilledFieldsBehavior.KEEP_SAMPLE, false, true)]
    [TestCase(UnfilledFieldsBehavior.CLEAR, false, false)]
    public void ATextBoxWhosePlaceholdersChangeLosesItsOlderCopy(UnfilledFieldsBehavior unfilledFields, bool isFilled, bool keepsOlderCopy)
    {
        var answer = Answer();
        if (isFilled)
            answer.Values!.Add(new FilledSlotAnswer { Slot = "meeting.location", Value = "Room ä ş 日本" });

        var textBox = TextBoxOf(40, "Location", 1500, 3000, 4000, 400, true, new W.Paragraph(new W.Run(new W.Text("Location: {{meeting.location}}") { Space = SpaceProcessingModeValues.Preserve })));
        using var stream = Fill(answer, unfilledFields, body => body.InsertAt(new W.Paragraph(new W.Run(textBox)), 0));
        using var document = WordprocessingDocument.Open(stream, false);
        var shape = document.MainDocumentPart!.Document!.Body!.Descendants<AlternateContent>().Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(shape.GetFirstChild<AlternateContentChoice>()!.Descendants<W.Paragraph>().Single().InnerText, Is.EqualTo(isFilled ? "Location: Room ä ş 日本" : unfilledFields is UnfilledFieldsBehavior.CLEAR ? "Location: " : "Location: {{meeting.location}}"));
            Assert.That(shape.GetFirstChild<AlternateContentFallback>(), keepsOlderCopy ? Is.Not.Null : Is.Null, "The copy in the older markup of shapes would still show the placeholder.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void APartlyPreparedTemplateTakesItsValuesAndTheContentInPlaceOfItsSampleText()
    {
        using var stream = TestPartlyPreparedTemplate.Create();
        var content = WordContent.Of(MARKDOWN);
        WordTemplateFilling filling;
        using (var template = WordprocessingDocument.Open(stream, false))
        {
            var reading = WordTemplateOutlineReader.Read(template);
            var request = new DocumentTemplateFillingRequest(reading.Outline, TestPartlyPreparedTemplate.StructureOf(reading.Outline), content.Texts, MEETING_DATE, US_ENGLISH, ChatRestrictions.NONE, true);
            var answer = new DocumentTemplateFillingAnswer
            {
                Values =
                [
                    new FilledSlotAnswer { Slot = "date", Value = "2026-12-03" },
                    new FilledSlotAnswer { Slot = reading.Outline.Slots.Single(slot => slot.Name == RECIPIENT_BOOKMARK).Id, Value = "Ms. Example" },
                ],
                Regions = [new FilledRegionAnswer { Region = TestPartlyPreparedTemplate.LETTER_REGION, Blocks = ["C1", "C2"] }],
                Omitted = [new OmittedBlockAnswer { Block = "C3", Reason = "REMARK_TO_USER" }],
            };

            var result = DocumentTemplateFillingChecker.Check(answer, request);
            Assert.That(result.IsAnswered, Is.True, result.Reason);
            filling = new WordTemplateFilling(result.Plan!, reading.Map.Fingerprints, UnfilledFieldsBehavior.HIGHLIGHT_SAMPLE, US_ENGLISH);
        }

        stream.Position = 0;
        var outcome = WordTemplateFiller.Fill(stream, content, filling, MarkdownWordConverter.HeadingLevelsOf(MARKDOWN), NullLogger.Instance).Outcome;
        stream.Position = 0;
        using var document = WordprocessingDocument.Open(stream, false);
        var paragraphs = document.MainDocumentPart!.Document!.Body!.Descendants<W.Paragraph>().Select(paragraph => paragraph.InnerText).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(paragraphs, Does.Contain($"Date: {WordDates.LongDateOf(MEETING_DATE, US_ENGLISH)}"), "The placeholder takes its value by its name.");
            Assert.That(paragraphs, Does.Contain("Dear Ms. Example,"), "The slot which the analysis found takes its value by its ID.");
            Assert.That(paragraphs, Does.Contain("Plan").And.Contain("The team agreed on the plan: ä ß € é ø ş ł ж 日本 한."));
            Assert.That(paragraphs, Does.Not.Contain(FIRST_LETTER_PARAGRAPH).And.Not.Contain(SECOND_LETTER_PARAGRAPH), "The content takes the place of the sample text.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    /// <summary>
    /// An answer which fills the date, the times, the participants, the number of the minutes, and the content, and
    /// leaves the next meeting unfilled.
    /// </summary>
    private static DocumentTemplateFillingAnswer Answer() => new()
    {
        Values =
        [
            new FilledSlotAnswer { Slot = "meeting.date", Value = "2026-12-03" },
            new FilledSlotAnswer { Slot = "Meeting.Start", Value = "14:30" },
            new FilledSlotAnswer { Slot = "meeting.end", Value = "15:00" },
            new FilledSlotAnswer { Slot = "meeting.participants", Value = "Ms. Example\n Mr. Sample \n" },
            new FilledSlotAnswer { Slot = "minutes.number", Value = "12" },
            new FilledSlotAnswer { Slot = "content", Blocks = ["C1", "C2"] },
        ],
        Regions = [],
        Collections = [new FilledCollectionAnswer { Collection = "agendaItem", Entries = [] }],
        Omitted = [new OmittedBlockAnswer { Block = "C3", Reason = "REMARK_TO_USER" }],
    };

    /// <summary>
    /// An answer which puts the content into two agenda items, the first with a task, the second without one.
    /// </summary>
    private static DocumentTemplateFillingAnswer AgendaAnswer() => new()
    {
        Values = [new FilledSlotAnswer { Slot = "meeting.date", Value = "2026-12-03" }],
        Regions = [],
        Collections =
        [
            new FilledCollectionAnswer
            {
                Collection = "agendaItem",
                Entries =
                [
                    new FilledEntryAnswer { Values = [new FilledSlotAnswer { Slot = "agendaItem.title", Value = "Budget" }, new FilledSlotAnswer { Slot = "agendaItem.content", Blocks = ["C1", "C2"] }, new FilledSlotAnswer { Slot = "agendaItem.actions", Value = "Ms. Example sends the plan" }] },
                    new FilledEntryAnswer { Values = [new FilledSlotAnswer { Slot = "agendaItem.title", Value = "Rollout" }] },
                ],
            },
        ],
        Omitted = [new OmittedBlockAnswer { Block = "C3", Reason = "REMARK_TO_USER" }],
    };

    /// <summary>
    /// Reads the prepared test template, checks the answer against it, and fills it as an export would, with the notice
    /// that AI generated the content when one is given.
    /// </summary>
    private static MemoryStream Fill(DocumentTemplateFillingAnswer answer, UnfilledFieldsBehavior unfilledFields, Action<W.Body>? changeBody = null, string disclosure = "") => Filled(answer, unfilledFields, changeBody, disclosure).Stream;

    /// <summary>
    /// Fills the prepared test template as Fill does, and returns what the result names besides.
    /// </summary>
    private static FilledTemplate Filled(DocumentTemplateFillingAnswer answer, UnfilledFieldsBehavior unfilledFields, Action<W.Body>? changeBody = null, string disclosure = "")
    {
        var stream = Create(new TestWordFormTemplateOptions(Placeholders: true));
        if (changeBody is not null)
        {
            using (var changed = WordprocessingDocument.Open(stream, true))
                changeBody(changed.MainDocumentPart!.Document!.Body!);

            stream.Position = 0;
        }

        var content = WordContent.Of(MARKDOWN, disclosure);
        WordTemplateFilling filling;
        using (var document = WordprocessingDocument.Open(stream, false))
        {
            var reading = WordTemplateOutlineReader.Read(document);
            var structure = PlaceholderStructure.Of(reading.Outline).Structure!;
            var request = new DocumentTemplateFillingRequest(reading.Outline, structure, content.Texts, MEETING_DATE, US_ENGLISH, ChatRestrictions.NONE, true);
            var result = DocumentTemplateFillingChecker.Check(answer, request);
            Assert.That(result.IsAnswered, Is.True, result.Reason);
            filling = new WordTemplateFilling(result.Plan!, reading.Map.Fingerprints, unfilledFields, US_ENGLISH);
        }

        stream.Position = 0;
        var fillResult = WordTemplateFiller.Fill(stream, content, filling, MarkdownWordConverter.HeadingLevelsOf(MARKDOWN), NullLogger.Instance);
        Assert.That(fillResult.Outcome, Is.EqualTo(WordFillOutcome.FILLED));
        stream.Position = 0;
        return new FilledTemplate(stream, fillResult);
    }

    private static W.Table AgendaTableOf(WordprocessingDocument document) => document.MainDocumentPart!.Document!.Body!.Elements<W.Table>().Single(candidate => candidate.InnerText.StartsWith(AGENDA_TOPIC_LABEL, StringComparison.Ordinal));

    private static W.Paragraph Paragraph(string text) => new(new W.Run(new W.Text(text) { Space = SpaceProcessingModeValues.Preserve }));

    /// <summary>
    /// Puts a table into a content control which groups it, as Word does to keep anybody from changing it by accident.
    /// </summary>
    private static void GroupOf(OpenXmlElement table)
    {
        var group = new W.SdtBlock(new W.SdtProperties(new W.SdtId { Val = 4711 }, new W.SdtContentGroup()), new W.SdtContentBlock());
        table.InsertBeforeSelf(group);
        table.Remove();
        group.SdtContentBlock!.Append(table);
    }

    private static W.SdtBlock GroupIn(WordprocessingDocument document) => document.MainDocumentPart!.Document!.Body!.Elements<W.SdtBlock>().Single(control => control.SdtProperties?.GetFirstChild<W.SdtContentGroup>() is not null);

    /// <summary>
    /// A filled test template with the result of filling it.
    /// </summary>
    private sealed record FilledTemplate(MemoryStream Stream, WordFillResult Result);

    private static List<string> ValidationErrorsOf(WordprocessingDocument document) => new OpenXmlValidator(FileFormatVersions.Office2019)
        .Validate(document)
        .Select(error => $"{error.Part?.Uri} {error.Path?.XPath}: {error.Description}")
        .ToList();
}