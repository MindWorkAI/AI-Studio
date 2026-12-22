using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tools;
using AIStudio.Tools.ToolCallingSystem.Harness;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks that an answer which stopped early keeps why, see ContentText.End, also when the model wrote
/// no word of it, see ContentText.IsEmpty.
/// </summary>
/// <remarks>
/// The message about it disappears after a few seconds, and the user may read the answer much later.
/// Without this, the answer looks finished, or is gone without a trace.
/// </remarks>
[TestFixture]
public sealed class AnswerEndTests
{
    private const string MODEL_ID = "model";

    private const string TEXT = "The first two sources agree on the dates. For the third one,";

    [TestCase(ToolCallingRoundEnd.TOKEN_LIMIT)]
    [TestCase(ToolCallingRoundEnd.CUT_OFF)]
    public void AnAnswerKeepsWhyItStoppedEarly(ToolCallingRoundEnd end)
    {
        var answer = new ContentText();
        Apply(answer, Text(TEXT), EndedEarly(string.Empty, end));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.End, Is.EqualTo(end));
            Assert.That(answer.Text, Is.EqualTo(TEXT), "The text stays as it was written.");
        }
    }

    [Test]
    public void AChunkWhichSaysNothingAboutTheEndKeepsIt()
    {
        var answer = new ContentText();
        Apply(answer, EndedEarly(TEXT, ToolCallingRoundEnd.TOKEN_LIMIT), Text(string.Empty));

        Assert.That(answer.End, Is.EqualTo(ToolCallingRoundEnd.TOKEN_LIMIT), "Every chunk but the last one is complete, and none of them takes the end back.");
    }

    [Test]
    public void AnAnswerWithoutAnEarlyEndIsComplete()
    {
        var answer = new ContentText();
        Apply(answer, Text(TEXT), Text(" the dates differ by a day."));

        Assert.That(answer.End, Is.EqualTo(ToolCallingRoundEnd.COMPLETE));
    }

    [Test]
    public void ACopyKeepsHowTheAnswerEnded()
    {
        var answer = new ContentText { Text = TEXT, End = ToolCallingRoundEnd.CUT_OFF };
        var copy = (ContentText)answer.DeepClone();

        Assert.That(copy.End, Is.EqualTo(ToolCallingRoundEnd.CUT_OFF), "The copied text is just as incomplete.");
    }

    [Test]
    public void AStoredAnswerKeepsHowItEnded()
    {
        var json = JsonSerializer.Serialize(new ContentText { Text = TEXT, End = ToolCallingRoundEnd.TOKEN_LIMIT }, WorkspaceBehaviour.JSON_OPTIONS);
        var loaded = JsonSerializer.Deserialize<ContentText>(json, WorkspaceBehaviour.JSON_OPTIONS)!;

        Assert.That(loaded.End, Is.EqualTo(ToolCallingRoundEnd.TOKEN_LIMIT), "Opened again later, the answer still says why it is incomplete.");
    }

    [Test]
    public void AnAnswerStoredBeforeIsComplete()
    {
        var loaded = JsonSerializer.Deserialize<ContentText>($$"""{ "text": "{{TEXT}}" }""", WorkspaceBehaviour.JSON_OPTIONS)!;

        Assert.That(loaded.End, Is.EqualTo(ToolCallingRoundEnd.COMPLETE), "An answer stored before AI Studio kept its end showed as complete, and so it stays.");
    }

    [TestCase(ToolCallingRoundEnd.TOKEN_LIMIT)]
    [TestCase(ToolCallingRoundEnd.CUT_OFF)]
    public void AnAnswerWhichStoppedBeforeItsFirstWordIsKept(ToolCallingRoundEnd end)
    {
        var answer = new ContentText();
        Apply(answer, EndedEarly(string.Empty, end));

        Assert.That(answer.IsEmpty, Is.False, "Without its text, the answer still says why it is incomplete.");
    }

    [TestCase("")]
    [TestCase(" \n ")]
    public void AnAnswerWithoutTextAndWithoutAnEarlyEndIsEmpty(string text)
    {
        var answer = new ContentText();
        Apply(answer, Text(text));

        Assert.That(answer.IsEmpty, Is.True, "A request which failed or which the user stopped leaves nothing worth keeping.");
    }

    [Test]
    public void AnAnswerWithTextIsNotEmpty()
    {
        var answer = new ContentText();
        Apply(answer, Text(TEXT));

        Assert.That(answer.IsEmpty, Is.False);
    }

    [Test]
    public void AStoredAnswerDoesNotStoreWhetherItIsEmpty()
    {
        var json = JsonSerializer.Serialize(new ContentText { End = ToolCallingRoundEnd.TOKEN_LIMIT }, WorkspaceBehaviour.JSON_OPTIONS);

        Assert.That(json, Does.Not.Contain("is_empty"), "Whether an answer is empty follows from what it holds.");
    }

    private static void Apply(ContentText answer, params ContentStreamChunk[] chunks)
    {
        foreach (var chunk in chunks)
            answer.ApplyStreamChunk(chunk, MODEL_ID, 1);
    }

    private static ContentStreamChunk Text(string text) => new(text, []);

    private static ContentStreamChunk EndedEarly(string text, ToolCallingRoundEnd end) => new(text, []) { End = end };
}