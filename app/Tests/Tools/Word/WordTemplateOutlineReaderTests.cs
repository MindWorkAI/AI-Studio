using AIStudio.Tools.Word;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;

using W = DocumentFormat.OpenXml.Wordprocessing;

using static AIStudio.Tests.Tools.Word.TestWordFormTemplate;

namespace AIStudio.Tests.Tools.Word;

[TestFixture]
public sealed class WordTemplateOutlineReaderTests
{
    [Test]
    public void TheTestTemplateIsValid()
    {
        using var stream = Create(TestWordFormTemplateOptions.ALL);
        using var document = WordprocessingDocument.Open(stream, false);
        var errors = new OpenXmlValidator(FileFormatVersions.Office2019).Validate(document).Select(error => $"{error.Part?.Uri} {error.Path?.XPath}: {error.Description}");
        Assert.That(errors, Is.Empty);
    }

    [Test]
    public void AShortParagraphInAStyleOfItsOwnIsASlot()
    {
        var outline = Read(new TestWordFormTemplateOptions()).Outline;
        var slot = outline.Slots.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(slot.Id, Is.EqualTo("S1"));
            Assert.That(slot.Kind, Is.EqualTo(WordSlotKind.PARAGRAPH));
            Assert.That(slot.Style, Is.EqualTo(SUBJECT_STYLE), "The style goes by the name Word gives it, not by its ID.");
            Assert.That(slot.Sample, Is.EqualTo(SAMPLE_SUBJECT));
            Assert.That(slot.Location, Is.EqualTo("body, first page"));
            Assert.That(slot.Block, Is.EqualTo("B1"));
            Assert.That(outline.Language, Is.EqualTo("en-US"));
        }
    }

    [Test]
    public void FormFieldsOfTheOlderKindAreSlots()
    {
        var slots = Read(new TestWordFormTemplateOptions(LegacyFormFields: true)).Outline.Slots;
        var date = SlotNamed(slots, DATE_FIELD);
        var urgent = SlotNamed(slots, URGENT_FIELD);
        var priority = SlotNamed(slots, PRIORITY_FIELD);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(date.Kind, Is.EqualTo(WordSlotKind.FORM_FIELD));
            Assert.That(date.Type, Is.EqualTo("date"));
            Assert.That(date.Sample, Is.EqualTo(SAMPLE_DATE));
            Assert.That(date.Hint, Does.Contain(DATE_HELP).And.Contain(DATE_FORMAT));
            Assert.That(date.MaxLength, Is.EqualTo(DATE_MAX_LENGTH));
            Assert.That(date.Labels, Is.EqualTo(new[] { "Date:" }), "The text before the field in its line labels it.");

            Assert.That(urgent.Type, Is.EqualTo("checkbox"));
            Assert.That(urgent.Sample, Is.EqualTo("checked"));
            Assert.That(urgent.Labels, Is.EqualTo(new[] { "Urgent:" }));

            Assert.That(priority.Type, Is.EqualTo("dropdown"));
            Assert.That(priority.Choices, Is.EqualTo(PRIORITIES));
            Assert.That(priority.Sample, Is.EqualTo(PRIORITIES[1]));
            Assert.That(priority.Labels, Is.EqualTo(new[] { "Priority:" }), "The label starts after the value before it.");

            Assert.That(slots.Select(slot => slot.Name), Does.Not.Contain(TODAY_FIELD), "A field which shows the current date takes no value.");
            Assert.That(slots.Where(slot => slot.Kind is WordSlotKind.BOOKMARK), Is.Empty, "The bookmark of a form field belongs to the form field.");
        }
    }

    [Test]
    public void FramesTakeTheirLabelsFromWhereTheyLieOnThePage()
    {
        var slots = Read(new TestWordFormTemplateOptions(FramedFields: true, HeaderLabels: true)).Outline.Slots;
        var field = SlotNamed(slots, FRAME_FIELD);
        var text = slots.Single(slot => slot.Kind is WordSlotKind.FRAME);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(field.Location, Is.EqualTo("body, first page, frame"));
            Assert.That(field.Labels, Is.EqualTo(new[] { LABEL_ABOVE_FRAME }), "A text box of the header right above the frame labels it.");
            Assert.That(text.Sample, Is.EqualTo(SAMPLE_FRAME_TEXT), "The line without a field of its own is a slot of the frame.");
            Assert.That(text.Labels, Is.EqualTo(new[] { LABEL_ABOVE_FRAME }));
            Assert.That(text.HasFixedLines, Is.True, "A frame of an exact height cuts off every line beyond its own.");
            Assert.That(SlotNamed(slots, FIRST_LINE_FIELD).Labels, Is.EqualTo(new[] { FIRST_LINE_LABEL }), "A label of two lines left of a frame of two lines labels it line by line.");
            Assert.That(SlotNamed(slots, SECOND_LINE_FIELD).Labels, Is.EqualTo(new[] { SECOND_LINE_LABEL }));
            Assert.That(SlotNamed(slots, FIRST_LINE_FIELD).Location, Does.EndWith("frame"), "The frame of these lines comes from their style.");
        }
    }

    [Test]
    public void BookmarksMarkValuesEmptyPlacesAndParagraphs()
    {
        var slots = Read(new TestWordFormTemplateOptions(Bookmarks: true)).Outline.Slots;
        var recipient = SlotNamed(slots, RECIPIENT_BOOKMARK);
        var insertion = SlotNamed(slots, INSERTION_BOOKMARK);
        var letter = SlotNamed(slots, LETTER_BOOKMARK);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(recipient.Kind, Is.EqualTo(WordSlotKind.BOOKMARK));
            Assert.That(recipient.Type, Is.EqualTo("text"));
            Assert.That(recipient.Sample, Is.EqualTo(SAMPLE_RECIPIENT));
            Assert.That(recipient.Labels, Is.EqualTo(new[] { "Dear" }));
            Assert.That(insertion.Type, Is.EqualTo("empty place"));
            Assert.That(insertion.Sample, Is.Null);
            Assert.That(letter.Type, Is.EqualTo("paragraphs"));
            Assert.That(letter.Lines, Is.EqualTo(2));
            Assert.That(letter.Sample, Is.EqualTo($"{FIRST_LETTER_PARAGRAPH} / {SECOND_LETTER_PARAGRAPH}"));
            Assert.That(slots.Select(slot => slot.Name), Has.None.StartsWith("_"), "Word keeps bookmarks with an underscore for itself.");
        }
    }

    [Test]
    public void FieldsOfTheSamePropertyAreOneSlotAndReferencesRepeatABookmark()
    {
        var reading = Read(new TestWordFormTemplateOptions(Bookmarks: true, PropertyFields: true));
        var slots = reading.Outline.Slots;
        var title = SlotNamed(slots, TITLE_PROPERTY);
        var checker = SlotNamed(slots, CHECKED_BY_PROPERTY);
        var date = slots.Single(slot => slot.Type is "DATE");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(title.Kind, Is.EqualTo(WordSlotKind.FIELD));
            Assert.That(title.Type, Is.EqualTo("DOCPROPERTY"));
            Assert.That(title.Sample, Is.EqualTo(SAMPLE_TITLE));
            Assert.That(title.RepeatedBy, Is.EqualTo(1), "The second field of the same property is the same slot.");
            Assert.That(reading.Map.Slots[title.Id].Fields, Has.Count.EqualTo(2));
            Assert.That(checker.Sample, Is.EqualTo(SAMPLE_CHECKER), "A name in quotation marks is read whole.");
            Assert.That(date.Hint, Does.Contain(DATE_PICTURE));
            Assert.That(slots.Select(slot => slot.Type), Has.None.EqualTo("PAGE"), "A page number takes no value.");
            Assert.That(SlotNamed(slots, RECIPIENT_BOOKMARK).RepeatedBy, Is.EqualTo(2), "The header repeats the name with a reference and with the short form of one.");
            Assert.That(reading.Map.References[RECIPIENT_BOOKMARK], Has.Count.EqualTo(2));
        }
    }

    [Test]
    public void CellsNextToShortLabelsAreSlots()
    {
        var cells = Read(new TestWordFormTemplateOptions(PropertiesTable: true)).Outline.Slots.Where(slot => slot.Kind is WordSlotKind.TABLE_CELL).ToList();
        Assert.That(cells, Has.Count.EqualTo(2));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(cells[0].Labels, Is.EqualTo(new[] { PROJECT_LABEL }));
            Assert.That(cells[0].Sample, Is.Null, "An empty cell waits for its value.");
            Assert.That(cells[1].Labels, Is.EqualTo(new[] { OWNER_LABEL }));
            Assert.That(cells[1].Sample, Is.EqualTo(SAMPLE_OWNER));
            Assert.That(cells[0].Location, Is.EqualTo("body, first page, table"));
        }
    }

    [Test]
    public void ContentControlsWhichTakeAValueAreSlots()
    {
        var slots = Read(new TestWordFormTemplateOptions(ContentControls: true)).Outline.Slots;
        var reference = SlotNamed(slots, REFERENCE_CONTROL);
        var title = SlotNamed(slots, TITLE_CONTROL);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(reference.Kind, Is.EqualTo(WordSlotKind.CONTENT_CONTROL));
            Assert.That(reference.Type, Is.EqualTo("text"));
            Assert.That(reference.Sample, Is.EqualTo(REFERENCE_PLACEHOLDER));
            Assert.That(reference.Hint, Does.Contain("placeholder"));
            Assert.That(reference.Labels, Is.EqualTo(new[] { "Reference:" }));
            Assert.That(SlotNamed(slots, DUE_DATE_CONTROL).Type, Is.EqualTo("date"));
            Assert.That(SlotNamed(slots, DUE_DATE_CONTROL).Labels, Is.EqualTo(new[] { "Due:" }), "The label starts after the control before it.");
            Assert.That(SlotNamed(slots, STATUS_CONTROL).Choices, Is.EqualTo(STATUSES));
            Assert.That(SlotNamed(slots, APPROVED_CONTROL).Sample, Is.EqualTo("unchecked"));
            Assert.That(title.RepeatedBy, Is.EqualTo(1), "Two controls bound to the same property are one slot.");
            Assert.That(slots.Select(slot => slot.Name), Does.Not.Contain(TITLE_IN_TEXT_CONTROL));
            Assert.That(SlotNamed(slots, INNER_CONTROL).Sample, Is.EqualTo(SAMPLE_INNER), "A group of controls is no slot, but the controls within it are.");
            Assert.That(slots.Select(slot => slot.Name), Has.None.EqualTo(PICTURE_CONTROL).And.None.EqualTo("Group"));
        }
    }

    [Test]
    public void ATextBoxWithACopyInTheOlderMarkupIsOneSlot()
    {
        var boxes = Read(new TestWordFormTemplateOptions(TextBox: true)).Outline.Slots.Where(slot => slot.Kind is WordSlotKind.TEXT_BOX).ToList();
        Assert.That(boxes, Has.Count.EqualTo(1));
        Assert.That(boxes[0].Sample, Is.EqualTo(SAMPLE_NUMBER));
    }

    [Test]
    public void HiddenTextIsLeftOut()
    {
        var json = WordTemplateOutlineJson.Write(Read(TestWordFormTemplateOptions.ALL).Outline);
        Assert.That(json, Does.Not.Contain(HIDDEN_INSTRUCTION));
        Assert.That(json, Does.Contain(SAMPLE_SUBJECT).And.Contain(LABEL_ABOVE_FRAME));
    }

    [Test]
    public void TheOutlineListsTheBlocksAndSections()
    {
        var outline = Read(new TestWordFormTemplateOptions(NoteColumns: true)).Outline;
        var blocks = outline.Blocks;
        var heading = blocks.Single(block => block.HeadingLevel is not null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(blocks[0].Style, Is.EqualTo(SUBJECT_STYLE));
            Assert.That(blocks[0].IsOnFirstPage, Is.True);
            Assert.That(blocks[1].BreaksPage, Is.True);
            Assert.That(heading.HeadingLevel, Is.EqualTo(1));
            Assert.That(heading.IsOnFirstPage, Is.False, "The page break ends the first page.");
            Assert.That(blocks.Count(block => block.Preview == SAMPLE_TEXT), Is.EqualTo(2), "A long run of the same style shows only its beginning.");
            Assert.That(blocks.Single(block => block.Preview == SAMPLE_ENTRY).Section, Is.EqualTo(2), "A new section starts a new run.");
            Assert.That(blocks.Single(block => block.EndsSection).Section, Is.EqualTo(1));
            Assert.That(blocks.Single(block => block.BreaksColumn).Section, Is.EqualTo(2));
            Assert.That(outline.Sections, Has.Count.EqualTo(2));
            Assert.That(outline.Sections[0].FirstBlock, Is.EqualTo("B1"));
            Assert.That(outline.Sections[1].LastBlock, Is.EqualTo(blocks[^1].Id));
            Assert.That(outline.Sections[1].ColumnWidths, Is.EqualTo(new[] { ENTRY_COLUMN_WIDTH, NOTE_COLUMN_WIDTH }));
            Assert.That(outline.Sections[1].ColumnLabels, Is.EqualTo(new[] { ENTRY_COLUMN_LABEL, NOTE_COLUMN_LABEL }), "Text boxes of the header above each column label it.");
            Assert.That(outline.Sections[0].ColumnLabels, Is.Null);
        }
    }

    [Test]
    public void ReadingTheSameTemplateTwiceGivesTheSameOutline()
    {
        var first = Read(TestWordFormTemplateOptions.ALL);
        var second = Read(TestWordFormTemplateOptions.ALL);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(WordTemplateOutlineJson.Write(second.Outline), Is.EqualTo(WordTemplateOutlineJson.Write(first.Outline)));
            Assert.That(second.Map.Slots.Values.Select(handle => handle.Fingerprint), Is.EqualTo(first.Map.Slots.Values.Select(handle => handle.Fingerprint)));
            Assert.That(first.Outline.Slots.Select(slot => slot.Id), Is.EqualTo(Enumerable.Range(1, first.Outline.Slots.Count).Select(number => $"S{number}")));
            Assert.That(first.Map.Slots.Keys, Is.EquivalentTo(first.Outline.Slots.Select(slot => slot.Id)));
            Assert.That(first.Map.Slots.Values.Select(handle => handle.Fingerprint).Distinct().Count(), Is.EqualTo(first.Map.Slots.Count), "Every slot has a fingerprint of its own.");
        }
    }

    [Test]
    public void ReadingChangesNothing()
    {
        using var stream = Create(TestWordFormTemplateOptions.ALL);
        using var document = WordprocessingDocument.Open(stream, true);
        var mainPart = document.MainDocumentPart!;
        var before = PartsOf(mainPart).Select(part => part.OuterXml).ToList();

        WordTemplateOutlineReader.Read(document);
        Assert.That(PartsOf(mainPart).Select(part => part.OuterXml), Is.EqualTo(before));
    }

    [Test]
    public void TheMapLeadsToTheElementsOfTheSlots()
    {
        using var stream = Create(TestWordFormTemplateOptions.ALL);
        using var document = WordprocessingDocument.Open(stream, false);
        var reading = WordTemplateOutlineReader.Read(document);
        var map = reading.Map;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(map.Blocks, Has.Count.EqualTo(reading.Outline.Blocks.Count), "The template has fewer blocks than the outline lists at most.");
            Assert.That(map.Slots.Values.Where(handle => handle.Elements.Count is 0), Is.Empty);
            Assert.That(map.Slots[SlotNamed(reading.Outline.Slots, DATE_FIELD).Id].Fields.Single().FormData, Is.Not.Null);
            Assert.That(map.Slots[SlotNamed(reading.Outline.Slots, RECIPIENT_BOOKMARK).Id].BookmarkEnd, Is.Not.Null);
            Assert.That(map.Slots[SlotNamed(reading.Outline.Slots, LETTER_BOOKMARK).Id].Paragraphs, Has.Count.EqualTo(2));
            Assert.That(map.Slots.Values.Where(handle => handle.Slot.Block is not null).Select(handle => handle.Elements[0].Ancestors<W.Body>().Any()), Has.All.True);
        }
    }

    private static WordTemplateReading Read(TestWordFormTemplateOptions options)
    {
        using var stream = Create(options);
        using var document = WordprocessingDocument.Open(stream, false);
        return WordTemplateOutlineReader.Read(document);
    }

    private static WordOutlineSlot SlotNamed(IEnumerable<WordOutlineSlot> slots, string name) => slots.Single(slot => slot.Name == name);

    private static IEnumerable<OpenXmlElement> PartsOf(MainDocumentPart mainPart) =>
    [
        mainPart.Document!,
        mainPart.StyleDefinitionsPart!.Styles!,
        ..mainPart.HeaderParts.Select(part => part.Header!),
    ];
}