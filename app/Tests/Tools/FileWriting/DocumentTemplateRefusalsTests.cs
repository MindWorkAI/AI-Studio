using AIStudio.AIOperations.DocumentTemplateFilling;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

namespace AIStudio.Tests.Tools.FileWriting;

/// <summary>
/// Checks how a tool words why a value does not fit a document template.
/// </summary>
[TestFixture]
public sealed class DocumentTemplateRefusalsTests
{
    private const string TEMPLATE = "Protokoll ä ß 日本";
    private const string PLACEHOLDER = "meeting.date";

    [TestCaseSource(nameof(AllKinds))]
    public void EveryValueWhichDoesNotFitHasATextForTheUserAndOneForTheModel(SlotValueIssueKind kind)
    {
        var issue = new SlotValueIssue(kind, PLACEHOLDER, 81, 80);
        var forTheModel = issue.DescribeForAI();

        var refusal = DocumentTemplateRefusals.DoesNotFit(TEMPLATE, DocumentTemplateFillingResult.NotAnswered(forTheModel, issue));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(forTheModel, Does.Contain(PLACEHOLDER));
            Assert.That(refusal.Message, Does.Contain($"'{PLACEHOLDER}'").And.Contain($"'{TEMPLATE}'").And.Not.Contain(forTheModel), "The text for the model of the AI task has no translation.");
            Assert.That(refusal.ErrorCode, Is.EqualTo(FileWritingErrorCodes.TEMPLATE_INVALID));
        }
    }

    [Test]
    public void AnotherReasonIsPassedOnAsItIs()
    {
        var refusal = DocumentTemplateRefusals.DoesNotFit(TEMPLATE, DocumentTemplateFillingResult.NotAnswered("The AI filled the slot S1 twice."));

        Assert.That(refusal.Message, Is.EqualTo($"The values do not fit the document template '{TEMPLATE}': The AI filled the slot S1 twice."));
    }

    private static IEnumerable<SlotValueIssueKind> AllKinds() => Enum.GetValues<SlotValueIssueKind>();
}