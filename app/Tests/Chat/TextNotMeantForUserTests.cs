using AIStudio.Chat;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks that the user never reads a note of AI Studio which a model wrote into its answer itself.
/// </summary>
/// <remarks>
/// AI Studio puts its note in front of the earlier answers in the request only, see ToolCallHistoryNote. A model
/// which sees it there may imitate it and open its new answer with one, and the chat showed it.
/// </remarks>
[TestFixture]
public sealed class TextNotMeantForUserTests
{
    private const string NOTE = $"{ToolCallHistoryNote.START_TAG}\nTool calls:\n- read_web_page {{\"url\":\"https://example.org/\"}}\n{ToolCallHistoryNote.END_TAG}";

    [Test]
    public void ANoteInFrontOfTheAnswerIsRemoved()
    {
        Assert.That($"{NOTE}\n\nThe answer.".RemoveTextNotMeantForUser(), Is.EqualTo("\n\nThe answer."));
    }

    [Test]
    public void ANoteBehindAThinkBlockIsRemoved()
    {
        Assert.That($"<think>Let me consider this.</think>\n{NOTE}\nThe answer.".RemoveTextNotMeantForUser(), Is.EqualTo("\n\nThe answer."));
    }

    [Test]
    public void ANoteStillOpenWhileStreamingHidesTheRest()
    {
        Assert.That($"{ToolCallHistoryNote.START_TAG}\nTool calls:\n- read_web".RemoveTextNotMeantForUser(), Is.Empty, "The note shows no line of its own while the answer streams.");
    }

    [Test]
    public void AnAnswerWithoutNoteIsNotCopied()
    {
        const string ANSWER = "The answer.";
        Assert.That(ANSWER.RemoveTextNotMeantForUser(), Is.SameAs(ANSWER), "The chat cleans the text with every render of a streamed answer.");
    }
}