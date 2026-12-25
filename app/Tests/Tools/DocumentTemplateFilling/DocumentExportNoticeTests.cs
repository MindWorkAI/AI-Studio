using System.Globalization;

using AIStudio.Settings.DataModel;
using AIStudio.Tools;
using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.DocumentWriting;
using AIStudio.Tools.Word;

namespace AIStudio.Tests.Tools.DocumentTemplateFilling;

/// <summary>
/// Checks what the user hears about what a filled document template lacks: the parts of the content which the AI left
/// out, and the values which AI Studio cannot write.
/// </summary>
[TestFixture]
public sealed class DocumentExportNoticeTests
{
    private const string TEMPLATE = "Letter";

    private const string IN_PLACE_OF_THE_SAMPLE = "so the content takes the place of its sample text instead.";

    private const string INTO_THE_PLACEHOLDER = "so the whole content goes into its placeholder of the content instead.";

    private const string MARKDOWN = """
                                    Here is your letter:

                                    ## Plan

                                    **Subject:** the plan of the team: ä ß € é ø ş ł ж 日本 한, which goes on far beyond the beginning.

                                    - Kickoff
                                    - Review

                                    The last paragraph.
                                    """;

    [Test]
    public void TheMessageNamesTheOneBlockLeftOut()
    {
        var message = DocumentExport.OmissionMessageOf(TEMPLATE, WordContent.Of(MARKDOWN), [0]);

        Assert.That(message, Is.EqualTo("The AI left one part of the content out of the document template 'Letter': 'Here is your letter:'"));
    }

    [Test]
    public void TheMessageNamesHowSeveralBlocksBeginAsAReaderReadsThem()
    {
        var message = DocumentExport.OmissionMessageOf(TEMPLATE, WordContent.Of(MARKDOWN), [1, 2, 3]);

        Assert.That(message, Is.EqualTo("The AI left 3 parts of the content out of the document template 'Letter': 'Plan', 'Subject: the plan of the team: ä ß € é…', 'Kickoff / Review'"));
    }

    [Test]
    public void TheMessageNamesAtMostThreeBlocks()
    {
        var message = DocumentExport.OmissionMessageOf(TEMPLATE, WordContent.Of(MARKDOWN), [0, 1, 3, 4]);

        Assert.That(message, Is.EqualTo("The AI left 4 parts of the content out of the document template 'Letter': 'Here is your letter:', 'Plan', 'Kickoff / Review', …"));
    }

    [Test]
    public void TheMessageNamesTheOnePlaceWhoseValueCannotBeWritten()
    {
        var message = DocumentExport.UnwrittenMessageOf(TEMPLATE, ["Recipient:"]);

        Assert.That(message, Is.EqualTo("The AI chose a value which AI Studio cannot write into the document template 'Letter': 'Recipient:'"));
    }

    [Test]
    public void TheMessageNamesAtMostThreePlacesAndThoseWithoutAName()
    {
        var message = DocumentExport.UnwrittenMessageOf(TEMPLATE, ["{{meeting.date}}", string.Empty, "A label of the template which goes on far beyond: ä ß € é ø ş ł ж 日本 한", "Reference"]);

        Assert.That(message, Is.EqualTo("The AI chose 4 values which AI Studio cannot write into the document template 'Letter': '{{meeting.date}}', a field without a name, 'A label of the template which goes on f…', …"));
    }

    [Test]
    public void AFilledTemplateWhichLacksBlocksAndValuesGetsANoticeForEach()
    {
        var notices = DocumentExport.NoticesOf(TEMPLATE, WordContent.Of(MARKDOWN), new WordFillResult(WordFillOutcome.FILLED, [0], ["Recipient:"])).ToList();

        Assert.That(notices, Is.EqualTo(new[]
        {
            "The AI left one part of the content out of the document template 'Letter': 'Here is your letter:'",
            "The AI chose a value which AI Studio cannot write into the document template 'Letter': 'Recipient:'",
        }));
    }

    [TestCase(nameof(WordFormulaOutcome.CONVERTED), null, Description = "A single formula which Pandoc does not know is worth no notice.")]
    [TestCase(nameof(WordFormulaOutcome.NO_PANDOC), "You can install Pandoc on the page 'Information'")]
    [TestCase(nameof(WordFormulaOutcome.FAILED), "The log of AI Studio tells why.")]
    public void FormulasWhichStayLatexGetANotice(string outcome, string? expected)
    {
        var notice = DocumentExport.FormulaNoticeOf(Enum.Parse<WordFormulaOutcome>(outcome));
        Assert.That(notice, expected is null ? Is.Null : Does.StartWith("The formulas in the document stay LaTeX").And.Contain(expected));
    }

    [Test]
    public void AFilledTemplateWhichLacksNothingGetsNoNotice()
    {
        Assert.That(DocumentExport.NoticesOf(TEMPLATE, WordContent.Of(MARKDOWN), WordFillResult.Of(WordFillOutcome.FILLED)), Is.Empty);
    }

    [Test]
    public void ATemplateTooLongForItsAnalysisNamesTheLimit()
    {
        var message = DocumentExport.IssueMessageOf(DocumentTemplateFillingIssue.TEMPLATE_TOO_LONG, TEMPLATE, false);

        Assert.That(message, Does.StartWith("The document template 'Letter' has more than 400 paragraphs and tables, too many for the AI to analyze it,"));
    }

    [TestCase(DocumentTemplateFillingIssue.NO_PROVIDER, false, IN_PLACE_OF_THE_SAMPLE)]
    [TestCase(DocumentTemplateFillingIssue.NO_PROVIDER, true, INTO_THE_PLACEHOLDER)]
    [TestCase(DocumentTemplateFillingIssue.NO_USABLE_ANSWER, false, IN_PLACE_OF_THE_SAMPLE)]
    [TestCase(DocumentTemplateFillingIssue.NO_USABLE_ANSWER, true, INTO_THE_PLACEHOLDER)]
    [TestCase(DocumentTemplateFillingIssue.TEMPLATE_UNREADABLE, false, IN_PLACE_OF_THE_SAMPLE)]
    [TestCase(DocumentTemplateFillingIssue.NO_USABLE_ANALYSIS, false, IN_PLACE_OF_THE_SAMPLE)]
    public void AnIssueTellsWhereTheContentGoesInstead(DocumentTemplateFillingIssue issue, bool holdsPlaceholderOfTheContent, string instead)
    {
        var message = DocumentExport.IssueMessageOf(issue, TEMPLATE, holdsPlaceholderOfTheContent);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(message, Does.Contain("'Letter'"));
            Assert.That(message, Does.Contain(instead), "Without a plan of the AI task, a prepared template takes the content into its placeholder of the content.");
        }
    }

    [TestCase(WordFillOutcome.TEMPLATE_DIFFERS_FROM_ANALYSIS, false, IN_PLACE_OF_THE_SAMPLE)]
    [TestCase(WordFillOutcome.TEMPLATE_DIFFERS_FROM_ANALYSIS, true, INTO_THE_PLACEHOLDER)]
    [TestCase(WordFillOutcome.TEMPLATE_NOT_SUPPORTED, false, IN_PLACE_OF_THE_SAMPLE)]
    [TestCase(WordFillOutcome.TEMPLATE_NOT_SUPPORTED, true, INTO_THE_PLACEHOLDER)]
    public void AnOutcomeTellsWhereTheContentGoesInstead(WordFillOutcome outcome, bool holdsPlaceholderOfTheContent, string instead)
    {
        Assert.That(DocumentExport.OutcomeMessageOf(outcome, TEMPLATE, holdsPlaceholderOfTheContent), Does.Contain(instead));
    }

    [Test]
    public void TheNoticesOfADocumentNameFirstWhereTheContentWentInstead()
    {
        var preparation = DocumentTemplateFillingPreparation.Failed(DocumentTemplateFillingIssue.NO_PROVIDER, true);
        var plan = new WordFillPlan(new Dictionary<string, WordSlotFill>(), new Dictionary<string, WordRegionFill>(), [], []);
        var filled = preparation with { Filling = new WordTemplateFilling(plan, new Dictionary<string, string>(), UnfilledFieldsBehavior.KEEP_SAMPLE, CultureInfo.InvariantCulture), Issue = DocumentTemplateFillingIssue.NONE };

        var unfilledNotices = NoticesOf(new DocumentWriteResult(DocumentWriteOutcome.WRITTEN, preparation, FormulaOutcome: WordFormulaOutcome.NO_PANDOC));
        var refusedNotices = NoticesOf(new DocumentWriteResult(DocumentWriteOutcome.WRITTEN, filled, WordFillResult.Of(WordFillOutcome.TEMPLATE_NOT_SUPPORTED)));
        var filledNotices = NoticesOf(new DocumentWriteResult(DocumentWriteOutcome.WRITTEN, filled, new WordFillResult(WordFillOutcome.FILLED, [0], [])));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(unfilledNotices, Has.Count.EqualTo(2));
            Assert.That(unfilledNotices[0], Does.StartWith("No model may see this content").And.Contain(INTO_THE_PLACEHOLDER));
            Assert.That(unfilledNotices[1], Does.StartWith("The formulas in the document stay LaTeX"));
            Assert.That(refusedNotices.Single(), Does.StartWith("AI Studio cannot write the content where the AI placed it").And.Contain(INTO_THE_PLACEHOLDER));
            Assert.That(filledNotices.Single(), Does.StartWith("The AI left one part of the content out"));
            Assert.That(NoticesOf(new DocumentWriteResult(DocumentWriteOutcome.WRITTEN)), Is.Empty, "A document without a template has nothing to tell.");
        }

        return;

        static List<string> NoticesOf(DocumentWriteResult result) => DocumentExport.NoticesOf(TEMPLATE, WordContent.Of(MARKDOWN), result).ToList();
    }
}