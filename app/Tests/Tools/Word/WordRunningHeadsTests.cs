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
/// Checks how the running heads of a Word template, <c>{{chapter.title}}</c> and <c>{{section.title}}</c>, become
/// fields which show the headings of the content.
/// </summary>
[TestFixture]
public sealed class WordRunningHeadsTests
{
    private const string NOVEL = "# The Novel ä ß € é ø ş ł ж 日本 한\n\n## The First Chapter\n\nIt began.\n\n### The Harbor ä ß € é ø ş ł ж 日本 한\n\nThe ship came.\n\n## The Second Chapter\n\nIt ended.";
    private const string SENTENCE = "Chapter: {{chapter.title}}, scene: {{section.title}}.";

    private static readonly CultureInfo US_ENGLISH = CultureInfo.GetCultureInfo("en-US");
    private static readonly DateOnly TODAY = new(2026, 12, 3);

    [Test]
    public void TheRunningHeadsShowTheHeadingsOfTheContent()
    {
        using var stream = Fill(NOVEL);
        using var document = WordprocessingDocument.Open(stream, false);
        var mainPart = document.MainDocumentPart!;
        var sentence = SentenceOf(mainPart.Document!.Body!);
        var runningHead = RunningHeadOf(mainPart);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ShownTextOf(sentence), Is.EqualTo("Chapter: The First Chapter, scene: The Harbor ä ß € é ø ş ł ж 日本 한."), "Until Word updates the fields, they show the first heading of their level.");
            Assert.That(sentence.Descendants<W.FieldCode>().Select(code => code.Text), Is.EqualTo(new[] { " STYLEREF 2 ", " STYLEREF 3 " }), "The content starts with its title, so its chapters stand on the second level.");
            Assert.That(runningHead.Descendants<W.FieldCode>().Select(code => code.Text), Is.EqualTo(new[] { " STYLEREF 2 " }));
            Assert.That(ShownTextOf(runningHead), Is.EqualTo("The First Chapter"));
            Assert.That(runningHead.Elements<W.Run>().Select(run => run.RunProperties?.Bold), Has.All.Not.Null, "The field takes the look of its placeholder.");
            Assert.That(mainPart.DocumentSettingsPart?.Settings?.GetFirstChild<W.UpdateFieldsOnOpen>(), Is.Not.Null, "A running head in the text shows the right heading only once Word updated it.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void WithoutATitleTheChaptersStandOnTheFirstLevel()
    {
        using var stream = Fill("It all began here.\n\n## Alpha\n\n### Beta\n\nThe text.\n\n## Gamma");
        using var document = WordprocessingDocument.Open(stream, false);
        var sentence = SentenceOf(document.MainDocumentPart!.Document!.Body!);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ShownTextOf(sentence), Is.EqualTo("Chapter: Alpha, scene: Beta."));
            Assert.That(sentence.Descendants<W.FieldCode>().Select(code => code.Text), Is.EqualTo(new[] { " STYLEREF 1 ", " STYLEREF 2 " }));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void WithoutAHeadingOfItsLevelARunningHeadStaysEmpty()
    {
        using var stream = Fill("# The Novel\n\n## The First Chapter\n\nIt began.");
        using var document = WordprocessingDocument.Open(stream, false);
        var sentence = SentenceOf(document.MainDocumentPart!.Document!.Body!);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ShownTextOf(sentence), Is.EqualTo("Chapter: The First Chapter, scene: ."), "Word would show an error for a heading which the document lacks.");
            Assert.That(sentence.Descendants<W.FieldCode>().Select(code => code.Text), Is.EqualTo(new[] { " STYLEREF 2 " }));
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void ARunningHeadInAHeaderNeedsNoUpdateWhenWordOpensTheDocument()
    {
        using var stream = Fill(NOVEL, withSentence: false);
        using var document = WordprocessingDocument.Open(stream, false);
        var mainPart = document.MainDocumentPart!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ShownTextOf(RunningHeadOf(mainPart)), Is.EqualTo("The First Chapter"));
            Assert.That(mainPart.DocumentSettingsPart?.Settings?.GetFirstChild<W.UpdateFieldsOnOpen>(), Is.Null, "Word finds the heading of each page itself whenever it lays out the pages.");
        }
    }

    [Test]
    public void ARunningHeadShowsTheLatexOfAFormula()
    {
        using var stream = Fill("# The Novel\n\n## The sum $a$\n\nIt began.");
        using var document = WordprocessingDocument.Open(stream, false);
        var body = document.MainDocumentPart!.Document!.Body!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ShownTextOf(SentenceOf(body)), Is.EqualTo("Chapter: The sum $a$, scene: ."));
            Assert.That(TestWordFormulas.ShownParagraphsOf(document), Does.Contain("The sum [a]"), "The heading itself holds a Word formula.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    /// <summary>
    /// Fills the prepared test template, without its table of contents, as an export without the AI task would, with a
    /// running head in its header and, when wanted, a sentence with both running heads at the start of its text.
    /// </summary>
    private static MemoryStream Fill(string markdown, bool withSentence = true)
    {
        var stream = Create(new TestWordFormTemplateOptions(Placeholders: true));
        using (var document = WordprocessingDocument.Open(stream, true))
        {
            var mainPart = document.MainDocumentPart!;
            var body = mainPart.Document!.Body!;

            // The table of contents would make Word update the fields anyway:
            body.Elements<W.Paragraph>().Single(paragraph => paragraph.InnerText == "{{toc}}").Remove();
            if (withSentence)
                body.InsertAt(new W.Paragraph(new W.Run(new W.Text(SENTENCE) { Space = SpaceProcessingModeValues.Preserve })), 0);

            HeaderOf(mainPart).Append(new W.Paragraph(new W.Run(new W.RunProperties(new W.Bold()), new W.Text("{{chapter.title}}"))));
        }

        stream.Position = 0;
        var content = WordContent.Of(markdown);
        WordTemplateFilling filling;
        using (var document = WordprocessingDocument.Open(stream, false))
        {
            var reading = WordTemplateOutlineReader.Read(document);
            var plan = WordPlaceholderFallback.PlanOf(WordPlaceholderLayout.Of(reading.Outline), content.Blocks.Count, TODAY, US_ENGLISH)!;
            filling = new WordTemplateFilling(plan, reading.Map.Fingerprints, UnfilledFieldsBehavior.HIGHLIGHT_SAMPLE, US_ENGLISH);
        }

        stream.Position = 0;
        Assert.That(WordTemplateFiller.Fill(stream, content, filling, MarkdownWordConverter.HeadingLevelsOf(markdown), NullLogger.Instance, TestWordFormulas.Of("a")).Outcome, Is.EqualTo(WordFillOutcome.FILLED));
        stream.Position = 0;
        return stream;
    }

    private static W.Header HeaderOf(MainDocumentPart mainPart) => mainPart.HeaderParts.Select(part => part.Header!).Single(header => header.InnerText.Contains(MINUTES_HEADER_TEXT));

    private static W.Paragraph RunningHeadOf(MainDocumentPart mainPart) => HeaderOf(mainPart).Elements<W.Paragraph>().Last();

    private static W.Paragraph SentenceOf(W.Body body) => body.Elements<W.Paragraph>().Single(paragraph => ShownTextOf(paragraph).StartsWith("Chapter: ", StringComparison.Ordinal));

    /// <summary>
    /// Returns the text which a paragraph shows, without the instructions of its fields.
    /// </summary>
    private static string ShownTextOf(W.Paragraph paragraph) => string.Concat(paragraph.Descendants<W.Text>().Select(text => text.Text));

    private static List<string> ValidationErrorsOf(WordprocessingDocument document) => new OpenXmlValidator(FileFormatVersions.Office2019)
        .Validate(document)
        .Select(error => $"{error.Part?.Uri} {error.Path?.XPath}: {error.Description}")
        .ToList();
}