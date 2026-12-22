using AIStudio.Chat;
using AIStudio.Provider;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks when an answer tells the user that the model is thinking.
/// </summary>
/// <remarks>
/// Some providers say that their model reasons, and some models write their thoughts into think tags, which the
/// stream takes out of the answer. All of them have to end in the same status, and the status has to go however
/// the stream ends. How long the model thought is what ThinkingStepsTests check.
/// </remarks>
[TestFixture]
public sealed class ContentTextThinkingTests
{
    private const string MODEL_ID = "test-model";

    [Test]
    public void NothingThinksBeforeTheFirstChunk()
    {
        var answer = new ContentText { InitialRemoteWait = true };
        Assert.That(answer.IsThinking, Is.False, "Until the first chunk, the chat says that it processes the prompt.");
    }

    [Test]
    public void ReasoningLastsUntilTheFirstText()
    {
        var answer = new ContentText { InitialRemoteWait = true };

        Apply(answer, Reasoning());
        var whileReasoning = answer.IsThinking;

        Apply(answer, new ContentStreamChunk(string.Empty, []));
        var afterAChunkWithoutText = answer.IsThinking;

        Apply(answer, new ContentStreamChunk("The answer.", []));
        var afterTheText = answer.IsThinking;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(whileReasoning, Is.True);
            Assert.That(afterAChunkWithoutText, Is.True, "A chunk without text, such as one with the usage, does not end the reasoning.");
            Assert.That(afterTheText, Is.False);
        }
    }

    [Test]
    public void AChunkWithoutTextIsNoThinkingOfItsOwn()
    {
        var answer = new ContentText { InitialRemoteWait = true };
        Apply(answer, new ContentStreamChunk(string.Empty, []));

        Assert.That(answer.IsThinking, Is.False, "Only the stream says that the model thinks, so that every step of thinking the answer keeps did happen.");
    }

    [TestCase("<think>", "</think>", Description = "DeepSeek, Qwen, and many more.")]
    [TestCase("[THINK]", "[/THINK]", Description = "The models of Mistral.")]
    public async Task ThinkingWhichTheServerLeavesInTheAnswerLetsTheModelThinkUntilTheAnswer(string open, string close)
    {
        //
        // A server without a reasoning parser passes the thinking on as text. The stream takes it out before it
        // reaches the answer, and says that the model reasons:
        //
        var answer = new ContentText { InitialRemoteWait = true };
        var thinking = new List<bool>();
        await foreach (var chunk in InlineThinkingSeparator.SeparateAsync(Stream($"{open}Let me", $" consider this.{close}", "\n\n", "The answer.")))
        {
            Apply(answer, chunk);
            thinking.Add(answer.IsThinking);
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(thinking, Is.EqualTo(new[] { true, true, true, false }), "The thinking and the line breaks after it are no answer yet.");
            Assert.That(answer.Text, Is.EqualTo("The answer."), "The thinking never reaches the text of the answer.");
            Assert.That(answer.ThinkingSteps, Has.Count.EqualTo(1), "The block of thinking is one step.");
        }
    }

    [Test]
    public void ReasoningLaterInTheAnswerShowsAgain()
    {
        var answer = new ContentText { InitialRemoteWait = true };

        Apply(answer, new ContentStreamChunk("Let me look that up.", []));
        var whileWriting = answer.IsThinking;

        Apply(answer, Reasoning());
        var whileReasoningAgain = answer.IsThinking;

        Apply(answer, new ContentStreamChunk(" Here it is.", []));
        var afterMoreText = answer.IsThinking;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(whileWriting, Is.False);
            Assert.That(whileReasoningAgain, Is.True, "After a tool, the model may reason again before it goes on writing.");
            Assert.That(afterMoreText, Is.False);
        }
    }

    [Test]
    public void TheEndOfTheStreamEndsTheThinking()
    {
        var answer = new ContentText { InitialRemoteWait = true };
        Apply(answer, Reasoning());

        // The job service of the chat ends a stream this way, without a word about reasoning:
        answer.IsStreaming = false;

        Assert.That(answer.IsThinking, Is.False);
    }

    private static ContentStreamChunk Reasoning() => new(string.Empty, []) { IsReasoning = true };

    private static async IAsyncEnumerable<ContentStreamChunk> Stream(params string[] contents)
    {
        foreach (var content in contents)
        {
            await Task.Yield();
            yield return new ContentStreamChunk(content, []);
        }
    }

    private static void Apply(ContentText answer, ContentStreamChunk chunk) => answer.ApplyStreamChunk(chunk, MODEL_ID, blockCount: 2);
}