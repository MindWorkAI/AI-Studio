using System.Globalization;
using System.Text;
using System.Xml.Linq;

using AIStudio.Tools.Word;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;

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

    private static readonly DateOnly DATE = new(2026, 11, 30);
    private static readonly CultureInfo US_ENGLISH = CultureInfo.GetCultureInfo("en-US");

    [Test]
    public void ATextFormFieldShowsAndKeepsItsValue()
    {
        using var stream = Create(new TestWordFormTemplateOptions(LegacyFormFields: true, FramedFields: true));
        using var document = WordprocessingDocument.Open(stream, true);

        var unsupported = Fill(document, new SlotValue(DATE_FIELD, DateFill()), new SlotValue(FRAME_FIELD, TextFill("A value ä ß € é ø ş ł ж 日本 한")));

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

        Fill(document, new SlotValue(URGENT_FIELD, new WordSlotFill(string.Empty, false, null, [])), new SlotValue(PRIORITY_FIELD, TextFill(PRIORITIES[2])));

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

        Fill(document, new SlotValue(REFERENCE_CONTROL, TextFill("Ref. 42\twith a tab")));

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

        Fill(document, new SlotValue(DUE_DATE_CONTROL, DateFill()), new SlotValue(STATUS_CONTROL, TextFill(STATUSES[1])), new SlotValue(APPROVED_CONTROL, new WordSlotFill(string.Empty, true, null, [])));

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
    public void BoundControlsWriteTheirStoreAndShowTheSameValue()
    {
        using var stream = Create(new TestWordFormTemplateOptions(ContentControls: true));
        using var document = WordprocessingDocument.Open(stream, true);
        var core = document.AddCoreFilePropertiesPart();
        using (var coreStream = core.GetStream(FileMode.Create, FileAccess.Write))
            coreStream.Write(Encoding.UTF8.GetBytes(CORE_PROPERTIES));

        Fill(document, new SlotValue(TITLE_CONTROL, TextFill("A new title")));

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
    public void ABindingWithoutItsStoreGoes()
    {
        using var stream = Create(new TestWordFormTemplateOptions(ContentControls: true));
        using var document = WordprocessingDocument.Open(stream, true);

        Fill(document, new SlotValue(TITLE_CONTROL, TextFill("A new title")));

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

        var unsupported = Fill(document, new SlotValue(STATUS_CONTROL, TextFill("Archived")), new SlotValue(PRIORITY_FIELD, TextFill("Urgent")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(unsupported, Has.Count.EqualTo(2));
            Assert.That(TextOf(ControlNamed(document, STATUS_CONTROL)), Is.EqualTo(STATUSES[0]));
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

    [TestCase("dd.MM.yyyy", "en-US", "30.11.2026")]
    [TestCase("M/d/yyyy", "de-DE", "11/30/2026", Description = "A slash stays a slash in every culture.")]
    [TestCase("d. MMMM yyyy", "de-DE", "30. November 2026")]
    [TestCase("d 'de' MMMM", "es-ES", "30 de noviembre")]
    [TestCase("d", "en-US", "30")]
    public void ADateTakesThePictureOfWord(string picture, string culture, string expected)
    {
        Assert.That(WordDates.Write(DATE, picture, CultureInfo.GetCultureInfo(culture)), Is.EqualTo(expected));
    }

    private static IReadOnlyList<string> Fill(WordprocessingDocument document, params SlotValue[] values)
    {
        var reading = WordTemplateOutlineReader.Read(document);
        var slots = values.ToDictionary(value => reading.Outline.Slots.Single(slot => slot.Name == value.Name).Id, value => value.Value);
        return WordTemplateFiller.FillSlots(document, reading.Map, new WordFillPlan(slots, new Dictionary<string, WordRegionFill>()), US_ENGLISH);
    }

    private static WordSlotFill TextFill(string text) => new(text, null, null, []);

    private static WordSlotFill DateFill() => new(WordDates.LongDateOf(DATE, US_ENGLISH), null, DATE, []);

    private static WordField FormFieldNamed(WordprocessingDocument document, string name) => document.MainDocumentPart!.Document!.Body!.Descendants<W.Paragraph>()
        .SelectMany(WordFields.Of)
        .Single(field => field.FormData?.GetFirstChild<W.FormFieldName>()?.Val?.Value == name);

    private static string ResultOf(WordField field) => string.Concat(field.Separate!.ElementsAfter().TakeWhile(element => element != field.End).SelectMany(element => element.Descendants<W.Text>()).Select(text => text.Text));

    private static OpenXmlElement ControlNamed(WordprocessingDocument document, string alias) => document.MainDocumentPart!.Document!.Descendants()
        .Single(element => element is W.SdtRun or W.SdtBlock && element.GetFirstChild<W.SdtProperties>()?.GetFirstChild<W.SdtAlias>()?.Val?.Value == alias);

    private static W.SdtProperties PropertiesOf(OpenXmlElement control) => control.GetFirstChild<W.SdtProperties>()!;

    private static string TextOf(OpenXmlElement control) => string.Concat(control.Descendants<W.Text>().Select(text => text.Text));

    private static List<string> ValidationErrorsOf(WordprocessingDocument document) => new OpenXmlValidator(FileFormatVersions.Office2019)
        .Validate(document)
        .Select(error => $"{error.Part?.Uri} {error.Path?.XPath}: {error.Description}")
        .ToList();

    /// <summary>
    /// What a test fills into the slot of a name.
    /// </summary>
    private sealed record SlotValue(string Name, WordSlotFill Value);
}