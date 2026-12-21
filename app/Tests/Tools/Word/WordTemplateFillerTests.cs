using System.Globalization;
using System.Text;
using System.Xml.Linq;

using AIStudio.Settings.DataModel;
using AIStudio.Tools.Word;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;

using Microsoft.Extensions.Logging.Abstractions;

using OP = DocumentFormat.OpenXml.CustomProperties;
using W = DocumentFormat.OpenXml.Wordprocessing;
using W14 = DocumentFormat.OpenXml.Office2010.Word;

using static AIStudio.Tests.Tools.Word.TestWordFormTemplate;

namespace AIStudio.Tests.Tools.Word;

/// <summary>
/// Checks how an export fills the slots of a Word template: form fields of the older kind and content controls.
/// </summary>
/// <remarks>
/// Each test fills the template of forms which TestWordFormTemplate builds, and checks the document afterward,
/// also with the validator of the Open XML SDK.
/// </remarks>
[TestFixture]
public sealed class WordTemplateFillerTests
{
    private const string CORE_PROPERTIES = """<cp:coreProperties xmlns:cp="http://schemas.openxmlformats.org/package/2006/metadata/core-properties" xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:title>Sample title</dc:title></cp:coreProperties>""";
    private const string DUBLIN_CORE = "http://purl.org/dc/elements/1.1/";
    private const string CORE_PROPERTIES_WITH_SUBJECT = """<cp:coreProperties xmlns:cp="http://schemas.openxmlformats.org/package/2006/metadata/core-properties" xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:title>Sample title</dc:title><dc:subject>Sample topic</dc:subject></cp:coreProperties>""";
    private const string CORE_STORE = "{6C3C8BC8-F283-45AE-878A-BAB7291924A1}";
    private const string CORE_NAMESPACES = "xmlns:ns0='http://purl.org/dc/elements/1.1/' xmlns:ns1='http://schemas.openxmlformats.org/package/2006/metadata/core-properties'";
    private const string SUBJECT_XPATH = "/ns1:coreProperties[1]/ns0:subject[1]";
    private const string SUBJECT_CONTROL = "Document subject";

    private const string EXTENDED_NAMESPACE = "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties";
    private const string EXTENDED_PROPERTIES = """<Properties xmlns="http://schemas.openxmlformats.org/officeDocument/2006/extended-properties"><Template>Normal.dotm</Template><Company>Sample company</Company><Pages>1</Pages><Application>Microsoft Office Word</Application></Properties>""";
    private const string EXTENDED_STORE = "{6668398D-A668-4E3E-A5EB-62B293D839F1}";
    private const string EXTENDED_NAMESPACES = "xmlns:ns0='http://schemas.openxmlformats.org/officeDocument/2006/extended-properties'";
    private const string COMPANY_XPATH = "/ns0:Properties[1]/ns0:Company[1]";
    private const string COMPANY_CONTROL = "Company";

    private const string DATE_TEXT = "30 November 2026";

    private const string LINKED_BOOKMARK = "LinkedRecipient";
    private const string NEXT_BOOKMARK = "NextRecipient";
    private const string EMPTY_CONTROL = "Empty reference";
    private const string MARKED_CONTROL = "Marked heading";
    private const string MARKED_BOOKMARK = "MarkedHeading";
    private const string MARKED_SAMPLE = "Sample heading";
    private const string ADDRESS_BOOKMARK = "AddressBlock";
    private const string CONTENT = "The text of the letter.";

    private static readonly DateOnly DATE = new(2026, 11, 30);
    private static readonly CultureInfo US_ENGLISH = CultureInfo.GetCultureInfo("en-US");

    [Test]
    public void ATextFormFieldShowsAndKeepsItsValue()
    {
        using var stream = Create(new TestWordFormTemplateOptions(LegacyFormFields: true, FramedFields: true));
        using var document = WordprocessingDocument.Open(stream, true);

        var unsupported = Fill(document, Named(DATE_FIELD, DateFill()), Named(FRAME_FIELD, TextFill("A value ä ß € é ø ş ł ж 日本 한")));

        var date = FormFieldNamed(document, DATE_FIELD);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(unsupported, Is.Empty);
            Assert.That(ResultOf(date), Is.EqualTo("30.11.2026"), "A date form field shows the date in its own format.");
            Assert.That(date.FormData!.GetFirstChild<W.TextInput>()!.GetFirstChild<W.DefaultTextBoxFormFieldString>()?.Val?.Value, Is.EqualTo("30.11.2026"), "Word keeps the value when it resets the fields of a form.");
            Assert.That(ResultOf(FormFieldNamed(document, FRAME_FIELD)), Is.EqualTo("A value ä ß € é ø ş ł ж 日本 한"));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ACheckBoxAndAListOfTheOlderKindTakeTheirValues()
    {
        using var stream = Create(new TestWordFormTemplateOptions(LegacyFormFields: true));
        using var document = WordprocessingDocument.Open(stream, true);

        Fill(document, Named(URGENT_FIELD, new WordSlotFill(string.Empty, false, null, [])), Named(PRIORITY_FIELD, TextFill(PRIORITIES[2])));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(FormFieldNamed(document, URGENT_FIELD).FormData!.Descendants<W.Checked>().Single().Val?.Value, Is.False);
            Assert.That(FormFieldNamed(document, PRIORITY_FIELD).FormData!.Descendants<W.DropDownListSelection>().Single().Val?.Value, Is.EqualTo(2));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ATextControlLosesItsPlaceholder()
    {
        using var stream = Create(new TestWordFormTemplateOptions(ContentControls: true));
        using var document = WordprocessingDocument.Open(stream, true);

        Fill(document, Named(REFERENCE_CONTROL, TextFill("Ref. 42\twith a tab")));

        var control = ControlNamed(document, REFERENCE_CONTROL);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(PropertiesOf(control).GetFirstChild<W.ShowingPlaceholder>(), Is.Null);
            Assert.That(control.Descendants<W.Text>().Select(text => text.Text), Is.EqualTo(new[] { "Ref. 42", "with a tab" }));
            Assert.That(control.Descendants<W.TabChar>().Count(), Is.EqualTo(1));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ADateAListAndACheckBoxControlShowWhatTheyStore()
    {
        using var stream = Create(new TestWordFormTemplateOptions(ContentControls: true));
        using var document = WordprocessingDocument.Open(stream, true);

        Fill(document, Named(DUE_DATE_CONTROL, DateFill()), Named(STATUS_CONTROL, TextFill(STATUSES[1])), Named(APPROVED_CONTROL, new WordSlotFill(string.Empty, true, null, [])));

        var dueDate = ControlNamed(document, DUE_DATE_CONTROL);
        var status = ControlNamed(document, STATUS_CONTROL);
        var approved = ControlNamed(document, APPROVED_CONTROL);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(dueDate), Is.EqualTo("11/30/2026"), "A date control shows the date in its own format.");
            Assert.That(PropertiesOf(dueDate).GetFirstChild<W.SdtContentDate>()!.FullDate?.Value.Date, Is.EqualTo(new DateTime(2026, 11, 30)));
            Assert.That(TextOf(status), Is.EqualTo(STATUSES[1]));
            Assert.That(PropertiesOf(status).GetFirstChild<W.SdtContentDropDownList>()!.LastValue?.Value, Is.EqualTo("final"));
            Assert.That(TextOf(approved), Is.EqualTo(char.ConvertFromUtf32(0x2612)), "A checked box shows the symbol the control states for it.");
            Assert.That(PropertiesOf(approved).GetFirstChild<W14.SdtContentCheckBox>()!.GetFirstChild<W14.Checked>()!.Val?.Value, Is.EqualTo(W14.OnOffValues.One));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ACheckBoxControlShowsItsSymbolInTheFontOfItsState()
    {
        using var stream = Create(new TestWordFormTemplateOptions(ContentControls: true));
        using var document = WordprocessingDocument.Open(stream, true);
        var checkBox = PropertiesOf(ControlNamed(document, APPROVED_CONTROL)).GetFirstChild<W14.SdtContentCheckBox>()!;
        checkBox.GetFirstChild<W14.CheckedState>()!.Font = "Wingdings";
        checkBox.GetFirstChild<W14.CheckedState>()!.Val = "00FE";
        var sample = ControlNamed(document, APPROVED_CONTROL).Descendants<W.Run>().Single();
        sample.PrependChild(new W.RunProperties(new W.RunFonts { Ascii = "MS Gothic", HighAnsi = "MS Gothic", EastAsia = "MS Gothic", Hint = W.FontTypeHintValues.EastAsia }, new W.Bold()));

        Fill(document, Named(APPROVED_CONTROL, new WordSlotFill(string.Empty, true, null, [])));

        var run = ControlNamed(document, APPROVED_CONTROL).Descendants<W.Run>().Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(ControlNamed(document, APPROVED_CONTROL)), Is.EqualTo(char.ConvertFromUtf32(0xFE)));
            Assert.That(run.RunProperties?.RunFonts?.Ascii?.Value, Is.EqualTo("Wingdings"), "Word shows the symbol of a state only in the font the state names.");
            Assert.That(run.RunProperties?.RunFonts?.HighAnsi?.Value, Is.EqualTo("Wingdings"));
            Assert.That(run.RunProperties?.RunFonts?.EastAsia?.Value, Is.EqualTo("Wingdings"));
            Assert.That(run.RunProperties?.Bold, Is.Not.Null, "The rest of the look stays.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void BoundControlsWriteTheirStoreAndShowTheSameValue()
    {
        using var stream = Create(new TestWordFormTemplateOptions(ContentControls: true));
        using var document = WordprocessingDocument.Open(stream, true);
        var core = document.AddCoreFilePropertiesPart();
        using (var coreStream = core.GetStream(FileMode.Create, FileAccess.Write))
            coreStream.Write(Encoding.UTF8.GetBytes(CORE_PROPERTIES));

        Fill(document, Named(TITLE_CONTROL, TextFill("A new title")));

        XDocument coreXml;
        using (var coreStream = core.GetStream(FileMode.Open, FileAccess.Read))
            coreXml = XDocument.Load(coreStream);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(coreXml.Descendants(XName.Get("title", DUBLIN_CORE)).Single().Value, Is.EqualTo("A new title"), "Word writes the store into every bound control when it opens the document.");
            Assert.That(TextOf(ControlNamed(document, TITLE_CONTROL)), Is.EqualTo("A new title"));
            Assert.That(TextOf(ControlNamed(document, TITLE_IN_TEXT_CONTROL)), Is.EqualTo("A new title"));
            Assert.That(document.MainDocumentPart!.Document!.Descendants<W.DataBinding>().Count(), Is.EqualTo(2));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ADateLongerThanItsFormFieldStaysUnwritten()
    {
        using var stream = Create(new TestWordFormTemplateOptions(LegacyFormFields: true));
        using var document = WordprocessingDocument.Open(stream, true);
        var input = FormFieldNamed(document, DATE_FIELD).FormData!.GetFirstChild<W.TextInput>()!;
        input.GetFirstChild<W.Format>()!.Val = "d. MMMM yyyy";

        var unsupported = Fill(document, Named(DATE_FIELD, DateFill()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(unsupported, Has.Count.EqualTo(1), "The date in the format of the field takes more characters than the field allows.");
            Assert.That(ResultOf(FormFieldNamed(document, DATE_FIELD)), Is.EqualTo(SAMPLE_DATE));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [TestCase(false, Description = "Two content controls bound to two nodes of the core properties.")]
    [TestCase(true, Description = "A DOCPROPERTY field of the title, and a content control bound to the subject.")]
    public void ValuesInTheSameStoreKeepEachOther(bool titleByField)
    {
        using var stream = Create(new TestWordFormTemplateOptions(ContentControls: !titleByField, PropertyFields: titleByField));
        using var document = WordprocessingDocument.Open(stream, true);
        var core = document.CoreFilePropertiesPart ?? document.AddCoreFilePropertiesPart();
        using (var coreStream = core.GetStream(FileMode.Create, FileAccess.Write))
            coreStream.Write(Encoding.UTF8.GetBytes(CORE_PROPERTIES_WITH_SUBJECT));

        // The control of the subject follows the title, so that its value goes into the store last:
        Append(document, BoundControlParagraph(SUBJECT_CONTROL, 94, new W.DataBinding { PrefixMappings = CORE_NAMESPACES, XPath = SUBJECT_XPATH, StoreItemId = CORE_STORE }, "Sample topic"));
        Fill(document, Named(titleByField ? TITLE_PROPERTY : TITLE_CONTROL, TextFill("A new title")), Named(SUBJECT_CONTROL, TextFill("A new subject ä ß € ş 日本")));

        XDocument coreXml;
        using (var coreStream = core.GetStream(FileMode.Open, FileAccess.Read))
            coreXml = XDocument.Load(coreStream);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(coreXml.Descendants(XName.Get("title", DUBLIN_CORE)).Single().Value, Is.EqualTo("A new title"), "The subject must not bring back the sample of the title.");
            Assert.That(coreXml.Descendants(XName.Get("subject", DUBLIN_CORE)).Single().Value, Is.EqualTo("A new subject ä ß € ş 日本"));
            Assert.That(TextOf(ControlNamed(document, SUBJECT_CONTROL)), Is.EqualTo("A new subject ä ß € ş 日本"));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ExtendedPropertiesKeepTheOrderOfTheirSchema()
    {
        using var stream = Create(new TestWordFormTemplateOptions());
        using var document = WordprocessingDocument.Open(stream, true);
        var extended = document.AddExtendedFilePropertiesPart();
        using (var extendedStream = extended.GetStream(FileMode.Create, FileAccess.Write))
            extendedStream.Write(Encoding.UTF8.GetBytes(EXTENDED_PROPERTIES));

        Append(document,
            new W.Paragraph([new W.Run(new W.Text("Manager: ") { Space = SpaceProcessingModeValues.Preserve }), ..FieldOf(" DOCPROPERTY Manager ", "Sample manager")]),
            BoundControlParagraph(COMPANY_CONTROL, 95, new W.DataBinding { PrefixMappings = EXTENDED_NAMESPACES, XPath = COMPANY_XPATH, StoreItemId = EXTENDED_STORE }, "Sample company"));
        var unsupported = Fill(document, Named("Manager", TextFill("Ms. Example")), Named(COMPANY_CONTROL, TextFill("Example Ltd.")));

        XDocument extendedXml;
        using (var extendedStream = extended.GetStream(FileMode.Open, FileAccess.Read))
            extendedXml = XDocument.Load(extendedStream);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(unsupported, Is.Empty);
            Assert.That(extendedXml.Root!.Elements().Select(element => element.Name.LocalName), Is.EqualTo(new[] { "Template", "Manager", "Company", "Pages", "Application" }));
            Assert.That(extendedXml.Root!.Element(XName.Get("Manager", EXTENDED_NAMESPACE))!.Value, Is.EqualTo("Ms. Example"));
            Assert.That(extendedXml.Root!.Element(XName.Get("Company", EXTENDED_NAMESPACE))!.Value, Is.EqualTo("Example Ltd."));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ABindingWithoutItsStoreGoes()
    {
        using var stream = Create(new TestWordFormTemplateOptions(ContentControls: true));
        using var document = WordprocessingDocument.Open(stream, true);

        Fill(document, Named(TITLE_CONTROL, TextFill("A new title")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(document.MainDocumentPart!.Document!.Descendants<W.DataBinding>(), Is.Empty, "Word would show the empty value of the missing store instead.");
            Assert.That(TextOf(ControlNamed(document, TITLE_IN_TEXT_CONTROL)), Is.EqualTo("A new title"));
        }
    }

    [Test]
    public void AValueAControlCannotTakeLeavesItAsItIs()
    {
        using var stream = Create(new TestWordFormTemplateOptions(ContentControls: true, LegacyFormFields: true));
        using var document = WordprocessingDocument.Open(stream, true);

        var unsupported = Fill(document, Named(STATUS_CONTROL, TextFill("Archived")), Named(PRIORITY_FIELD, TextFill("Urgent")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(unsupported, Has.Count.EqualTo(2));
            Assert.That(TextOf(ControlNamed(document, STATUS_CONTROL)), Is.EqualTo(STATUSES[0]));
        }
    }

    [TestCase(UnfilledFieldsBehavior.HIGHLIGHT_SAMPLE, true)]
    [TestCase(UnfilledFieldsBehavior.KEEP_SAMPLE, false)]
    public void ABookmarkWhichEndsWithinALinkKeepsItsSampleLikeAnUnfilledOne(UnfilledFieldsBehavior unfilledFields, bool isHighlighted)
    {
        using var stream = Create();
        using var document = WordprocessingDocument.Open(stream, true);
        var sample = new W.Run(new W.Text("Sample Person"));
        Prepend(document, LinkedBookmarkParagraph(sample));

        var unsupported = FillWith(document, unfilledFields, [], Named(LINKED_BOOKMARK, TextFill("Ms. Example")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(unsupported, Has.Count.EqualTo(1), "The filler reports the value it cannot write.");
            Assert.That(sample.InnerText, Is.EqualTo("Sample Person"));
            Assert.That(HighlightOf(sample) == W.HighlightColorValues.Yellow, Is.EqualTo(isHighlighted), "The sample shows that nobody filled it, as the setting says.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [TestCase(UnfilledFieldsBehavior.CLEAR)]
    [TestCase(UnfilledFieldsBehavior.KEEP_SAMPLE)]
    [TestCase(UnfilledFieldsBehavior.HIGHLIGHT_SAMPLE)]
    public void AValueWithinABookmarkAroundParagraphsStays(UnfilledFieldsBehavior unfilledFields)
    {
        using var stream = Create();
        using var document = WordprocessingDocument.Open(stream, true);
        Prepend(document,
            new W.Paragraph(new W.Run(new W.Text("Address:"))),
            new W.Paragraph(new W.BookmarkStart { Name = ADDRESS_BOOKMARK, Id = "93" }, new W.Run(new W.Text("Sample Company"))),
            new W.Paragraph(new W.SimpleField(new W.Run(new W.Text("«Name»"))) { Instruction = " MERGEFIELD Name " }, new W.BookmarkEnd { Id = "93" }),
            new W.Paragraph(new W.Run(new W.Text("End."))));

        var slots = WordTemplateOutlineReader.Read(document).Outline.Slots;
        var unsupported = FillWith(document, unfilledFields, slots.Where(slot => slot.Kind is not WordSlotKind.FIELD).Select(slot => (Func<WordOutlineSlot, bool>)(candidate => candidate.Id == slot.Id)), new SlotValue(slot => slot.Kind is WordSlotKind.FIELD, TextFill("Person A")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(slots.Select(slot => slot.Name), Has.No.Member(ADDRESS_BOOKMARK), "A bookmark around paragraphs which hold a slot of their own is no slot, so that neither value takes the place of the other.");
            Assert.That(unsupported, Is.Empty);
            Assert.That(ParagraphTextsOf(document), Does.Contain("Person A"));
            Assert.That(ParagraphTextsOf(document), Does.Contain("Sample Company"));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void AContentControlWithoutContentStaysAsItIsAndIsReported()
    {
        using var stream = Create();
        using var document = WordprocessingDocument.Open(stream, true);
        Prepend(document, EmptyControlParagraph());

        var unsupported = FillWith(document, UnfilledFieldsBehavior.HIGHLIGHT_SAMPLE, [], Named(EMPTY_CONTROL, TextFill("A-17")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(unsupported, Has.Count.EqualTo(1));
            Assert.That(ControlNamed(document, EMPTY_CONTROL).GetFirstChild<W.SdtContentRun>(), Is.Null);
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void APlaceholderWhoseParagraphNoLongerFitsItStaysAndIsReported()
    {
        using var stream = Create();
        using var document = WordprocessingDocument.Open(stream, true);
        var paragraph = new W.Paragraph(
            new W.Run(new W.Text("Date: {{date}}, recipient: ") { Space = SpaceProcessingModeValues.Preserve }),
            new W.BookmarkStart { Name = NEXT_BOOKMARK, Id = "92" },
            new W.Run(new W.Text("Sample Person")),
            new W.BookmarkEnd { Id = "92" });

        Prepend(document, paragraph);

        // A value which brings a placeholder of its own into the paragraph changes the number of its placeholders:
        var unsupported = FillWith(document, UnfilledFieldsBehavior.HIGHLIGHT_SAMPLE, [], Named(NEXT_BOOKMARK, TextFill("Ms. {{title}}")), Named("date", TextFill(DATE_TEXT)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(unsupported, Has.Count.EqualTo(1), "The value of the placeholder is missing, so the filler reports it.");
            Assert.That(paragraph.InnerText, Is.EqualTo("Date: {{date}}, recipient: Ms. {{title}}"));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void TheResultOfAFilledTemplateNamesThePlacesWhoseValueItLacks()
    {
        using var stream = Create();
        using (var document = WordprocessingDocument.Open(stream, true))
            Prepend(document, LinkedBookmarkParagraph(new W.Run(new W.Text("Sample Person"))), EmptyControlParagraph());

        stream.Position = 0;
        var result = FillTemplate(stream, Named(LINKED_BOOKMARK, TextFill("Ms. Example")), Named(EMPTY_CONTROL, TextFill("A-17")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Outcome, Is.EqualTo(WordFillOutcome.FILLED));
            Assert.That(result.UnwrittenPlaces, Is.EqualTo(new[] { "Recipient:", "Reference:" }));
        }
    }

    [Test]
    public void NewTextLeavesOutWhatOnlyBelongsToTheSample()
    {
        var sample = new W.Run(new W.RunProperties(new W.RunStyle { Val = "PlaceholderText" }, new W.Bold(), new W.Highlight { Val = W.HighlightColorValues.Yellow }, new W.Vanish()), new W.Text("hidden"));
        var visible = new W.Run(new W.RunProperties(new W.RunStyle { Val = "PlaceholderText" }, new W.Italic(), new W.Highlight { Val = W.HighlightColorValues.Yellow }), new W.Text("sample"));

        var look = WordSlotText.LookOf([sample, visible], null, new HashSet<string> { "PlaceholderText" });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(look?.GetFirstChild<W.Italic>(), Is.Not.Null, "The first visible run gives the look.");
            Assert.That(look?.GetFirstChild<W.Bold>(), Is.Null);
            Assert.That(look?.GetFirstChild<W.Highlight>(), Is.Null);
            Assert.That(look?.GetFirstChild<W.RunStyle>(), Is.Null);
        }
    }

    [Test]
    public void ABookmarkKeepsCoveringItsValue()
    {
        using var stream = Create(new TestWordFormTemplateOptions(Bookmarks: true));
        using var document = WordprocessingDocument.Open(stream, true);

        var unsupported = Fill(document, Named(RECIPIENT_BOOKMARK, TextFill("Ms. Example")), Named(INSERTION_BOOKMARK, TextFill("Inserted")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(unsupported, Is.Empty);
            Assert.That(TextWithin(document, RECIPIENT_BOOKMARK), Is.EqualTo("Ms. Example"), "Fields which repeat the bookmark show the new text.");
            Assert.That(ParagraphsWithin(document, RECIPIENT_BOOKMARK).Single().InnerText, Is.EqualTo("Dear Ms. Example,"));
            Assert.That(TextWithin(document, INSERTION_BOOKMARK), Is.EqualTo("Inserted"), "An empty place gets its text between the start and the end of the bookmark.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [TestCase(3)]
    [TestCase(1)]
    public void ABookmarkAroundParagraphsTakesALinePerParagraph(int lines)
    {
        using var stream = Create(new TestWordFormTemplateOptions(Bookmarks: true));
        using var document = WordprocessingDocument.Open(stream, true);
        var expected = Enumerable.Range(1, lines).Select(line => $"Line {line}").ToList();

        Fill(document, Named(LETTER_BOOKMARK, TextFill(string.Join('\n', expected))));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ParagraphsWithin(document, LETTER_BOOKMARK).Select(paragraph => paragraph.InnerText), Is.EqualTo(expected), "The bookmark still covers every line.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ABookmarkAroundParagraphsLeavesThoseItOnlyTouches()
    {
        using var stream = Create(new TestWordFormTemplateOptions(EdgeBookmarks: true));
        using var document = WordprocessingDocument.Open(stream, true);

        var unsupported = Fill(document, Named(CLOSING_BOOKMARK, TextFill("New body.")), Named(LABELED_BOOKMARK, TextFill("New text.")));

        var texts = ParagraphTextsOf(document);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(unsupported, Is.Empty);
            Assert.That(texts, Does.Contain(CLOSING), "The bookmark ends at the start of the closing, so the closing stays.");
            Assert.That(texts, Does.Contain($"{BOOKMARK_LABEL} "), "The bookmark starts behind the label, so the label stays.");
            Assert.That(texts, Has.None.EqualTo(SECOND_BODY_PARAGRAPH).And.None.EqualTo(TEXT_BELOW_THE_LABEL));
            Assert.That(TextWithin(document, CLOSING_BOOKMARK), Is.EqualTo("New body."));
            Assert.That(TextWithin(document, LABELED_BOOKMARK), Is.EqualTo("New text."));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ClearingABookmarkAroundParagraphsLeavesThoseItOnlyTouches()
    {
        using var stream = Create(new TestWordFormTemplateOptions(EdgeBookmarks: true));
        using var document = WordprocessingDocument.Open(stream, true);

        FillWith(document, UnfilledFieldsBehavior.CLEAR, [slot => slot.Name == CLOSING_BOOKMARK, slot => slot.Name == LABELED_BOOKMARK]);

        var texts = ParagraphTextsOf(document);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(texts, Does.Contain(CLOSING));
            Assert.That(texts, Does.Contain($"{BOOKMARK_LABEL} "));
            Assert.That(texts, Has.None.EqualTo(FIRST_BODY_PARAGRAPH).And.None.EqualTo(TEXT_BELOW_THE_LABEL));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void AFrameTakesFurtherLinesAtItsPosition()
    {
        using var stream = Create(new TestWordFormTemplateOptions(FramedFields: true));
        using var document = WordprocessingDocument.Open(stream, true);

        Fill(document, Showing(SAMPLE_FRAME_TEXT, TextFill("First line\nSecond line")));

        var framed = document.MainDocumentPart!.Document!.Body!.Elements<W.Paragraph>().Where(paragraph => paragraph.InnerText is "First line" or "Second line").ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(framed, Has.Count.EqualTo(2));
            Assert.That(framed.Select(paragraph => paragraph.ParagraphProperties?.FrameProperties), Has.All.Not.Null, "A further line takes the frame of the line before it.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ACellATextBoxAndAParagraphTakeTheirValues()
    {
        using var stream = Create(new TestWordFormTemplateOptions(PropertiesTable: true, TextBox: true));
        using var document = WordprocessingDocument.Open(stream, true);

        var unsupported = Fill(document, Showing(SAMPLE_OWNER, TextFill("Ms. Example\nDepartment")), Showing(SAMPLE_NUMBER, TextFill("R-2026-17")), Showing(SAMPLE_SUBJECT, TextFill("A new subject")));

        var body = document.MainDocumentPart!.Document!.Body!;
        var owner = body.Descendants<W.Table>().Single().Elements<W.TableRow>().ElementAt(1).Elements<W.TableCell>().ElementAt(1);
        var subject = body.Elements<W.Paragraph>().Single(paragraph => paragraph.ParagraphProperties?.ParagraphStyleId?.Val?.Value == SUBJECT_STYLE_ID);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(unsupported, Is.Empty);
            Assert.That(owner.Elements<W.Paragraph>().Select(paragraph => paragraph.InnerText), Is.EqualTo(new[] { "Ms. Example", "Department" }));
            Assert.That(body.Descendants<W.TextBoxContent>().Single().InnerText, Is.EqualTo("R-2026-17"));
            Assert.That(body.Descendants<AlternateContentFallback>(), Is.Empty, "Word before 2010 would still show the sample of the text box.");
            Assert.That(subject.InnerText, Is.EqualTo("A new subject"));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void DocPropertyFieldsShowTheNewPropertyAndKeepIt()
    {
        using var stream = Create(new TestWordFormTemplateOptions(PropertyFields: true));
        using var document = WordprocessingDocument.Open(stream, true);

        var unsupported = Fill(document, Named(TITLE_PROPERTY, TextFill("A new title")), Named(CHECKED_BY_PROPERTY, TextFill("Ms. Example")));

        var results = FieldsOf(document.MainDocumentPart!.Document!.Body!).Where(field => field.Keyword is "DOCPROPERTY").Select(field => field.Result);
        var custom = document.CustomFilePropertiesPart!.Properties!.Elements<OP.CustomDocumentProperty>().Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(unsupported, Is.Empty);
            Assert.That(results, Is.EqualTo(new[] { "A new title", "Ms. Example", "A new title" }));
            Assert.That(CoreTitleOf(document), Is.EqualTo("A new title"), "Word shows the property again when it updates the field.");
            Assert.That(custom.Name?.Value, Is.EqualTo(CHECKED_BY_PROPERTY), "A property the document lacks becomes a custom property.");
            Assert.That(custom.PropertyId?.Value, Is.GreaterThanOrEqualTo(2));
            Assert.That(custom.InnerText, Is.EqualTo("Ms. Example"));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void TheDateOfTheDocumentBecomesText()
    {
        using var stream = Create(new TestWordFormTemplateOptions(PropertyFields: true));
        using var document = WordprocessingDocument.Open(stream, true);

        var unsupported = Fill(document, Showing("1 January 2000", DateFill()));

        var paragraph = document.MainDocumentPart!.Document!.Body!.Elements<W.Paragraph>().Single(candidate => WordFields.Of(candidate).Any(field => field.Keyword is "PAGE"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(unsupported, Is.Empty);
            Assert.That(WordFields.Of(paragraph).Select(field => field.Keyword), Is.EqualTo(new[] { "DOCPROPERTY", "PAGE" }), "Word would update the field to the day somebody opens the document.");
            Assert.That(paragraph.Descendants<W.Text>().Select(text => text.Text), Does.Contain(DATE_TEXT));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void FieldsWhichRepeatABookmarkShowItsNewText()
    {
        using var stream = Create(new TestWordFormTemplateOptions(Bookmarks: true, PropertyFields: true));
        using var document = WordprocessingDocument.Open(stream, true);

        Fill(document, Named(RECIPIENT_BOOKMARK, TextFill("Ms. Example")));

        var header = document.MainDocumentPart!.HeaderParts.Select(part => part.Header!).Single(candidate => candidate.InnerText.Contains(HEADER_TEXT));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(FieldsOf(header).Select(field => field.Result), Is.EqualTo(new[] { "Ms. Example", "Ms. Example" }), "A REF field and the short form of a reference repeat the bookmark.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ABookmarkWithinAFilledContentControlStaysAndItsFieldsShowTheNewText()
    {
        using var stream = Create(new TestWordFormTemplateOptions(ContentControls: true));
        using var document = WordprocessingDocument.Open(stream, true);
        Append(document, MarkedControlParagraph(), new W.Paragraph(FieldOf($" REF {MARKED_BOOKMARK} \\h ", MARKED_SAMPLE).Prepend(new W.Run(new W.Text("See: ") { Space = SpaceProcessingModeValues.Preserve }))));

        Fill(document, Named(MARKED_CONTROL, TextFill("New heading")));

        var body = document.MainDocumentPart!.Document!.Body!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(ControlNamed(document, MARKED_CONTROL)), Is.EqualTo("New heading"));
            Assert.That(TextWithin(document, MARKED_BOOKMARK), Is.EqualTo("New heading"), "The bookmark keeps covering the text of the control.");
            Assert.That(FieldsOf(body).Single(field => field.Keyword is "REF").Result, Is.EqualTo("New heading"), "A REF field repeats the new text of the bookmark.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void AClearedContentControlKeepsItsBookmark()
    {
        using var stream = Create(new TestWordFormTemplateOptions(ContentControls: true));
        using var document = WordprocessingDocument.Open(stream, true);
        Append(document, MarkedControlParagraph());

        FillWith(document, UnfilledFieldsBehavior.CLEAR, [slot => slot.Name == MARKED_CONTROL]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(ControlNamed(document, MARKED_CONTROL)), Is.Empty);
            Assert.That(TextWithin(document, MARKED_BOOKMARK), Is.Empty, "The bookmark stays, so that fields which repeat it find it.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void UnfilledSamplesAreMarkedInYellow()
    {
        using var stream = Create(new TestWordFormTemplateOptions(LegacyFormFields: true, PropertiesTable: true));
        using var document = WordprocessingDocument.Open(stream, true);

        FillWith(document, UnfilledFieldsBehavior.HIGHLIGHT_SAMPLE, [slot => slot.Name == DATE_FIELD, slot => slot.Sample == SAMPLE_OWNER]);

        var owner = document.MainDocumentPart!.Document!.Body!.Descendants<W.TableCell>().Single(cell => cell.InnerText == SAMPLE_OWNER);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(WordFieldResults.ShownRunsOf(FormFieldNamed(document, DATE_FIELD)).Select(HighlightOf), Has.All.EqualTo(W.HighlightColorValues.Yellow));
            Assert.That(owner.Descendants<W.Run>().Select(HighlightOf), Has.All.EqualTo(W.HighlightColorValues.Yellow));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void AClearedTextBoxLosesItsSampleAlsoInItsOlderCopy()
    {
        using var stream = Create(new TestWordFormTemplateOptions(TextBox: true));
        using var document = WordprocessingDocument.Open(stream, true);

        FillWith(document, UnfilledFieldsBehavior.CLEAR, [slot => slot.Sample == SAMPLE_NUMBER]);

        var body = document.MainDocumentPart!.Document!.Body!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(body.Descendants<W.TextBoxContent>().Select(box => box.InnerText), Has.None.Contains(SAMPLE_NUMBER));
            Assert.That(body.Descendants<AlternateContentFallback>().Select(copy => copy.InnerText), Has.None.Contains(SAMPLE_NUMBER), "Word before 2010 would still show the sample.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void TheMarkOfAnUnfilledSampleGoesBeforeThePropertiesOfNewerVersionsOfWord()
    {
        using var stream = Create(new TestWordFormTemplateOptions(Bookmarks: true));
        using var document = WordprocessingDocument.Open(stream, true);
        var body = document.MainDocumentPart!.Document!.Body!;
        var start = body.Descendants<W.BookmarkStart>().Single(candidate => candidate.Name?.Value == RECIPIENT_BOOKMARK);
        var sample = start.ElementsAfter().OfType<W.Run>().First();
        sample.PrependChild(new W.RunProperties(new W.FontSize { Val = "22" }, new W14.Ligatures { Val = W14.LigaturesValues.Standard }));

        FillWith(document, UnfilledFieldsBehavior.HIGHLIGHT_SAMPLE, [slot => slot.Name == RECIPIENT_BOOKMARK]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(HighlightOf(sample), Is.EqualTo(W.HighlightColorValues.Yellow));
            Assert.That(sample.RunProperties!.ChildElements.Select(element => element.LocalName), Is.EqualTo(new[] { "sz", "highlight", "ligatures" }), "The schema puts the properties of Word 2010 and later after those of the older versions.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void UnfilledSamplesGoWhenTheSettingSaysSo()
    {
        using var stream = Create(new TestWordFormTemplateOptions(LegacyFormFields: true, PropertiesTable: true, ContentControls: true));
        using var document = WordprocessingDocument.Open(stream, true);

        FillWith(document, UnfilledFieldsBehavior.CLEAR, [slot => slot.Name == DATE_FIELD, slot => slot.Sample == SAMPLE_OWNER, slot => slot.Name == INNER_CONTROL, slot => slot.Name == REFERENCE_CONTROL]);

        var date = FormFieldNamed(document, DATE_FIELD);
        var table = document.MainDocumentPart!.Document!.Body!.Descendants<W.Table>().Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ResultOf(date), Is.EqualTo(new string((char)0x2002, 5)), "Word shows an empty text form field like this.");
            Assert.That(date.FormData!.Descendants<W.DefaultTextBoxFormFieldString>(), Is.Empty);
            Assert.That(table.Elements<W.TableRow>().ElementAt(1).Elements<W.TableCell>().ElementAt(1).InnerText, Is.Empty);
            Assert.That(TextOf(ControlNamed(document, INNER_CONTROL)), Is.Empty);
            Assert.That(TextOf(ControlNamed(document, REFERENCE_CONTROL)), Is.EqualTo(REFERENCE_PLACEHOLDER), "A control which shows its placeholder has no sample to clear.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [TestCase("dd.MM.yyyy", "en-US", "30.11.2026")]
    [TestCase("M/d/yyyy", "de-DE", "11/30/2026", Description = "A slash stays a slash in every culture.")]
    [TestCase("d. MMMM yyyy", "de-DE", "30. November 2026")]
    [TestCase("d 'de' MMMM", "es-ES", "30 de noviembre")]
    [TestCase("d", "en-US", "30")]
    [TestCase("DD.MM.YYYY", "de-DE", "30.11.2026", Description = "Word reads the day and the year in both cases.")]
    [TestCase("D. MMMM YY", "de-DE", "30. November 26")]
    [TestCase("'DD' MM", "de-DE", "DD 11", Description = "Quoted text stays as it is.")]
    public void ADateTakesThePictureOfWord(string picture, string culture, string expected)
    {
        Assert.That(WordDates.Write(DATE, picture, CultureInfo.GetCultureInfo(culture)), Is.EqualTo(expected));
    }

    private static IReadOnlyList<string> Fill(WordprocessingDocument document, params SlotValue[] values) => FillWith(document, UnfilledFieldsBehavior.KEEP_SAMPLE, [], values);

    private static IReadOnlyList<string> FillWith(WordprocessingDocument document, UnfilledFieldsBehavior unfilledFields, IEnumerable<Func<WordOutlineSlot, bool>> unfilled, params SlotValue[] values)
    {
        var reading = WordTemplateOutlineReader.Read(document);
        var slots = values.ToDictionary(value => reading.Outline.Slots.Single(value.Matches).Id, value => value.Value);
        var unfilledIds = unfilled.Select(matches => reading.Outline.Slots.Single(matches).Id).ToList();
        return WordTemplateFiller.FillSlots(document, reading.Map, new WordFillPlan(slots, new Dictionary<string, WordRegionFill>(), unfilledIds, []), unfilledFields, US_ENGLISH);
    }

    /// <summary>
    /// Fills a template as a whole, as an export does, with values only.
    /// </summary>
    private static WordFillResult FillTemplate(MemoryStream stream, params SlotValue[] values)
    {
        WordTemplateFilling filling;
        using (var document = WordprocessingDocument.Open(stream, true, new OpenSettings { AutoSave = false }))
        {
            var reading = WordTemplateOutlineReader.Read(document);
            var slots = values.ToDictionary(value => reading.Outline.Slots.Single(value.Matches).Id, value => value.Value);
            filling = new WordTemplateFilling(new WordFillPlan(slots, new Dictionary<string, WordRegionFill>(), [], []), reading.Map.Fingerprints, UnfilledFieldsBehavior.HIGHLIGHT_SAMPLE, US_ENGLISH);
        }

        stream.Position = 0;
        var result = WordTemplateFiller.Fill(stream, WordContent.Of(CONTENT), filling, MarkdownWordConverter.HeadingLevelsOf(CONTENT), NullLogger.Instance);
        stream.Position = 0;
        return result;
    }

    /// <summary>
    /// Puts paragraphs at the start of the body, in their order.
    /// </summary>
    private static void Prepend(WordprocessingDocument document, params W.Paragraph[] paragraphs)
    {
        var body = document.MainDocumentPart!.Document!.Body!;
        var first = body.FirstChild;
        foreach (var paragraph in paragraphs)
            body.InsertBefore(paragraph, first);
    }

    /// <summary>
    /// Puts paragraphs at the end of the body, before the properties of its last section, in their order.
    /// </summary>
    private static void Append(WordprocessingDocument document, params W.Paragraph[] paragraphs)
    {
        var body = document.MainDocumentPart!.Document!.Body!;
        var sectionProperties = body.GetFirstChild<W.SectionProperties>();
        foreach (var paragraph in paragraphs)
        {
            if (sectionProperties is null)
                body.Append(paragraph);
            else
                body.InsertBefore(paragraph, sectionProperties);
        }
    }

    /// <summary>
    /// Returns a paragraph with a content control of plain text which is bound to a node of a store.
    /// </summary>
    private static W.Paragraph BoundControlParagraph(string alias, int id, W.DataBinding binding, string sample) => new(
        new W.SdtRun(
            new W.SdtProperties(new W.SdtAlias { Val = alias }, new W.SdtId { Val = id }, binding, new W.SdtContentText()),
            new W.SdtContentRun(new W.Run(new W.Text(sample) { Space = SpaceProcessingModeValues.Preserve }))));

    /// <summary>
    /// Returns a paragraph with a bookmark which starts before its sample and ends within a link, as Word leaves one
    /// when somebody turns the sample into a link.
    /// </summary>
    private static W.Paragraph LinkedBookmarkParagraph(W.Run sample) => new(
        new W.Run(new W.Text("Recipient: ") { Space = SpaceProcessingModeValues.Preserve }),
        new W.BookmarkStart { Name = LINKED_BOOKMARK, Id = "90" },
        new W.Hyperlink(sample, new W.BookmarkEnd { Id = "90" }) { Anchor = "_top" });

    /// <summary>
    /// Returns a paragraph with a content control of plain text which has no content at all, not even its placeholder.
    /// </summary>
    private static W.Paragraph EmptyControlParagraph() => new(
        new W.Run(new W.Text("Reference: ") { Space = SpaceProcessingModeValues.Preserve }),
        new W.SdtRun(new W.SdtProperties(new W.SdtAlias { Val = EMPTY_CONTROL }, new W.SdtId { Val = 91 }, new W.SdtContentText())));

    /// <summary>
    /// Returns a paragraph with a content control of plain text whose sample a bookmark covers, e.g., for REF fields.
    /// </summary>
    private static W.Paragraph MarkedControlParagraph() => new(
        new W.Run(new W.Text("Heading: ") { Space = SpaceProcessingModeValues.Preserve }),
        new W.SdtRun(
            new W.SdtProperties(new W.SdtAlias { Val = MARKED_CONTROL }, new W.SdtId { Val = 92 }, new W.SdtContentText()),
            new W.SdtContentRun(new W.BookmarkStart { Name = MARKED_BOOKMARK, Id = "903" }, new W.Run(new W.Text(MARKED_SAMPLE)), new W.BookmarkEnd { Id = "903" })));

    private static IEnumerable<WordField> FieldsOf(OpenXmlElement part) => part.Descendants<W.Paragraph>().SelectMany(WordFields.Of);

    private static W.HighlightColorValues? HighlightOf(W.Run run) => run.RunProperties?.Highlight?.Val?.Value;

    private static string CoreTitleOf(WordprocessingDocument document)
    {
        using var coreStream = document.CoreFilePropertiesPart!.GetStream(FileMode.Open, FileAccess.Read);
        return XDocument.Load(coreStream).Descendants(XName.Get("title", DUBLIN_CORE)).Single().Value;
    }

    private static WordSlotFill TextFill(string text) => new(text, null, null, []);

    private static WordSlotFill DateFill() => new(WordDates.LongDateOf(DATE, US_ENGLISH), null, DATE, []);

    private static WordField FormFieldNamed(WordprocessingDocument document, string name) => document.MainDocumentPart!.Document!.Body!.Descendants<W.Paragraph>()
        .SelectMany(WordFields.Of)
        .Single(field => field.FormData?.GetFirstChild<W.FormFieldName>()?.Val?.Value == name);

    private static string ResultOf(WordField field) => string.Concat(field.Separate!.ElementsAfter().TakeWhile(element => element != field.End).SelectMany(element => element.Descendants<W.Text>()).Select(text => text.Text));

    private static OpenXmlElement ControlNamed(WordprocessingDocument document, string alias) => document.MainDocumentPart!.Document!.Descendants()
        .Single(element => element is W.SdtRun or W.SdtBlock && element.GetFirstChild<W.SdtProperties>()?.GetFirstChild<W.SdtAlias>()?.Val?.Value == alias);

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
    /// Returns the paragraphs of the body from the one with the start of a bookmark to the one with its end.
    /// </summary>
    private static List<W.Paragraph> ParagraphsWithin(WordprocessingDocument document, string bookmark)
    {
        var body = document.MainDocumentPart!.Document!.Body!;
        var start = body.Descendants<W.BookmarkStart>().Single(candidate => candidate.Name?.Value == bookmark);
        var end = body.Descendants<W.BookmarkEnd>().Single(candidate => candidate.Id?.Value == start.Id?.Value);
        var first = start.Ancestors<W.Paragraph>().First();
        var last = end.Ancestors<W.Paragraph>().First();
        return body.Elements<W.Paragraph>().SkipWhile(paragraph => paragraph != first).TakeWhile(paragraph => paragraph != last).Append(last).ToList();
    }

    private static List<string> ParagraphTextsOf(WordprocessingDocument document) => document.MainDocumentPart!.Document!.Body!.Elements<W.Paragraph>().Select(paragraph => paragraph.InnerText).ToList();

    private static W.SdtProperties PropertiesOf(OpenXmlElement control) => control.GetFirstChild<W.SdtProperties>()!;

    private static string TextOf(OpenXmlElement control) => string.Concat(control.Descendants<W.Text>().Select(text => text.Text));

    private static List<string> ValidationErrorsOf(WordprocessingDocument document) => new OpenXmlValidator(FileFormatVersions.Office2019)
        .Validate(document)
        .Select(error => $"{error.Part?.Uri} {error.Path?.XPath}: {error.Description}")
        .ToList();

    private static SlotValue Named(string name, WordSlotFill value) => new(slot => slot.Name == name, value);

    private static SlotValue Showing(string sample, WordSlotFill value) => new(slot => slot.Sample == sample, value);

    /// <summary>
    /// What a test fills into the slot it finds in the outline.
    /// </summary>
    private sealed record SlotValue(Func<WordOutlineSlot, bool> Matches, WordSlotFill Value);
}