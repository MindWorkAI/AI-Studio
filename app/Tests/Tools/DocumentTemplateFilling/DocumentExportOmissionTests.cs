using AIStudio.Tools;
using AIStudio.Tools.Word;

namespace AIStudio.Tests.Tools.DocumentTemplateFilling;

/// <summary>
/// Checks what the user hears about the parts of the content which the AI left out of a filled document template.
/// </summary>
[TestFixture]
public sealed class DocumentExportOmissionTests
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
}