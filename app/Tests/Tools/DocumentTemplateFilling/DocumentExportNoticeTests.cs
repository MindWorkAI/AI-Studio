using AIStudio.Tools;
using AIStudio.Tools.DocumentTemplateFilling;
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

        Assert.That(message, Is.EqualTo("The AI chose 4 values which AI Studio cannot write into the document template 'Letter': '{{meeting.date}}', a place without a name, 'A label of the template which goes on f…', …"));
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

    [Test]
    public void AFilledTemplateWhichLacksNothingGetsNoNotice()
    {
        Assert.That(DocumentExport.NoticesOf(TEMPLATE, WordContent.Of(MARKDOWN), WordFillResult.Of(WordFillOutcome.FILLED)), Is.Empty);
    }

    [Test]
    public void ATemplateTooLongForItsAnalysisNamesTheLimit()
    {
        var message = DocumentExport.IssueMessageOf(DocumentTemplateFillingIssue.TEMPLATE_TOO_LONG, TEMPLATE);

        Assert.That(message, Does.StartWith("The document template 'Letter' has more than 400 paragraphs and tables, too many for the AI to analyze it,"));
    }
}