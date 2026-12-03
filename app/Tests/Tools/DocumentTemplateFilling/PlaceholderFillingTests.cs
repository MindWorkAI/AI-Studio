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

using W = DocumentFormat.OpenXml.Wordprocessing;

using static AIStudio.Tests.Tools.Word.TestWordFormTemplate;

namespace AIStudio.Tests.Tools.DocumentTemplateFilling;

/// <summary>
/// Checks how an export fills the placeholders of a prepared Word template: from the answer of the AI task, through
/// its check, to the document.
/// </summary>
[TestFixture]
public sealed class PlaceholderFillingTests
{
    private const string MARKDOWN = "## Plan\n\nThe team agreed on the plan: ä ß € é ø ş ł ж 日本 한.\n\nHere are your minutes:";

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
        Omitted = [new OmittedBlockAnswer { Block = "C3", Reason = "REMARK_TO_USER" }],
    };

    /// <summary>
    /// Reads the prepared test template, checks the answer against it, and fills it as an export would.
    /// </summary>
    private static MemoryStream Fill(DocumentTemplateFillingAnswer answer, UnfilledFieldsBehavior unfilledFields, Action<W.Body>? changeBody = null)
    {
        var stream = Create(new TestWordFormTemplateOptions(Placeholders: true));
        if (changeBody is not null)
        {
            using (var changed = WordprocessingDocument.Open(stream, true))
                changeBody(changed.MainDocumentPart!.Document!.Body!);

            stream.Position = 0;
        }

        var content = WordContent.Of(MARKDOWN);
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
        var outcome = WordTemplateFiller.Fill(stream, content, filling, MarkdownWordConverter.HeadingLevelsOf(MARKDOWN), NullLogger.Instance);
        Assert.That(outcome, Is.EqualTo(WordFillOutcome.FILLED));
        stream.Position = 0;
        return stream;
    }

    private static List<string> ValidationErrorsOf(WordprocessingDocument document) => new OpenXmlValidator(FileFormatVersions.Office2019)
        .Validate(document)
        .Select(error => $"{error.Part?.Uri} {error.Path?.XPath}: {error.Description}")
        .ToList();
}