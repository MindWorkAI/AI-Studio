using AIStudio.AIOperations.ConversationSummary;
using AIStudio.Chat;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Chat.Charts;

/// <summary>
/// Checks that a chart leaves the chat as its title and its table, and that its anchor stays behind.
/// </summary>
/// <remarks>
/// Only the chat knows the anchor. A document would show it as text, and a model which reads it may write one itself.
/// The transcript, "Send to", and the documents are checked next to the other rules of these paths.
/// </remarks>
[TestFixture]
public sealed class ChartOutsideTheChatTests
{
    [Test]
    public void ACopiedOrExportedAnswerHoldsTheTableButNoAnchor()
    {
        var answer = TestChart.Answer();
        var textBefore = answer.Text;

        answer.TryGetExportMarkdown(out var markdown);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(markdown, Is.EqualTo(TestChart.ANSWER_OUTSIDE_THE_CHAT));
            Assert.That(answer.Text, Is.EqualTo(textBefore), "The chat finds the chart by its anchor.");
        }
    }

    [Test]
    public void TheModelReadsAnEarlierChartWithoutItsAnchor()
    {
        var block = Block(TestChart.Answer(), out var text);

        Assert.That(ToolCallHistoryNote.TextForModel(block, text), Is.EqualTo(TestChart.ANSWER_OUTSIDE_THE_CHAT), "The model might write such an anchor itself.");
    }

    [Test]
    public void ASummarizedChatKeepsTheTableOfTheLastAnswer()
    {
        Assert.That(ConversationSummaryInput.TextOfKeptMessage(Block(TestChart.Answer(), out _)), Is.EqualTo(TestChart.ANSWER_OUTSIDE_THE_CHAT));
    }

    [Test]
    public async Task AnERIServerReceivesNoAnchor()
    {
        var thread = new ChatThread { Blocks = [Block(TestChart.Answer(), out _)] };

        var sent = await thread.ToERIChatThread();

        Assert.That(sent.ContentBlocks.Single().Content, Is.EqualTo(TestChart.ANSWER_OUTSIDE_THE_CHAT));
    }

    [Test]
    public void ATextWithoutChartsIsNotCopied()
    {
        const string TEXT = "An answer without charts.";

        Assert.That(TEXT.RemoveTextNotMeantOutsideTheChat(), Is.SameAs(TEXT));
    }

    private static ContentBlock Block(ContentText answer, out string text)
    {
        text = answer.Text;
        return new() { Time = DateTimeOffset.UnixEpoch, ContentType = ContentType.TEXT, Role = ChatRole.AI, Content = answer };
    }
}