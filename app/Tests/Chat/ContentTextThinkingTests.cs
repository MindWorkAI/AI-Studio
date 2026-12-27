using AIStudio.Chat;
using AIStudio.Provider;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks when an answer tells the user that the model is thinking.
/// </summary>
/// <remarks>
/// Some providers say that their model reasons, others send nothing to read for a while, and some models write
/// their thoughts into think tags. All of them have to end in the same status, and the status has to go however
/// the stream ends.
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
    public void AChunkWithoutTextLetsTheModelThink()
    {
        var answer = new ContentText { InitialRemoteWait = true };
        Apply(answer, new ContentStreamChunk(string.Empty, []));

        Assert.That(answer.IsThinking, Is.True, "A provider which does not say that its model reasons still sends nothing to read yet.");
    }

    [Test]
    public void ThinkTagsLetTheModelThinkUntilTheAnswer()
    {
        var answer = new ContentText { InitialRemoteWait = true };

        Apply(answer, new ContentStreamChunk("<think>Let me", []));
        var whileTheBlockIsOpen = answer.IsThinking;

        Apply(answer, new ContentStreamChunk(" consider this.</think>", []));
        var afterTheBlock = answer.IsThinking;

        Apply(answer, new ContentStreamChunk("\n\n", []));
        var afterTheLineBreaks = answer.IsThinking;

        Apply(answer, new ContentStreamChunk("The answer.", []));
        var afterTheAnswer = answer.IsThinking;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(whileTheBlockIsOpen, Is.True);
            Assert.That(afterTheBlock, Is.True, "A closed think block is no answer yet.");
            Assert.That(afterTheLineBreaks, Is.True, "Neither are the line breaks after it.");
            Assert.That(afterTheAnswer, Is.False);
        }
    }

    [Test]
    public async Task ThinkingWhichTheServerLeavesInTheAnswerLetsTheModelThinkUntilTheAnswer()
    {
        //
        // Mistral writes its thinking between [THINK] and [/THINK], and a server without a reasoning parser passes
        // it on as text. The stream takes it out before it reaches the answer, and says that the model reasons:
        //
        var answer = new ContentText { InitialRemoteWait = true };
        var thinking = new List<bool>();
        await foreach (var chunk in InlineThinkingSeparator.SeparateAsync(Stream("[THINK]Let me", " consider this.[/THINK]", "\n\n", "The answer.")))
        {
            Apply(answer, chunk);
            thinking.Add(answer.IsThinking);
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(thinking, Is.EqualTo(new[] { true, true, true, false }), "The thinking and the line breaks after it are no answer yet.");
            Assert.That(answer.Text, Is.EqualTo("The answer."), "The thinking never reaches the text of the answer.");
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

    [Test]
    public void AChunkTakesBackOnlyTheEndOfTheText()
    {
        var answer = new ContentText { InitialRemoteWait = true };
        Apply(answer, new ContentStreamChunk("It is sunny.", []));
        Apply(answer, new ContentStreamChunk("\n\nLet me look", []));
        Apply(answer, TakingBack("\n\nLet me look".Length));
        var afterTakingBack = answer.Text;
        var thinksWithTextLeft = answer.IsThinking;

        Apply(answer, TakingBack("sunny.".Length, "rainy."));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterTakingBack, Is.EqualTo("It is sunny."), "Only the characters at the end go, the text before them stays.");
            Assert.That(thinksWithTextLeft, Is.False, "There is still something to read.");
            Assert.That(answer.Text, Is.EqualTo("It is rainy."), "The content of the chunk follows what is left.");
        }
    }

    [Test]
    public void TakingBackAllTextLetsTheModelThinkAgain()
    {
        var answer = new ContentText { InitialRemoteWait = true };
        Apply(answer, new ContentStreamChunk("Let me look", []));
        var whileWriting = answer.IsThinking;

        // More than there is, which must not end in an exception:
        Apply(answer, TakingBack(1_000));
        var afterTakingBack = answer.IsThinking;
        var textAfterTakingBack = answer.Text;

        Apply(answer, new ContentStreamChunk("It is sunny.", []));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(whileWriting, Is.False);
            Assert.That(afterTakingBack, Is.True, "With the text gone, there is nothing to read until the model writes again.");
            Assert.That(textAfterTakingBack, Is.Empty);
            Assert.That(answer.IsThinking, Is.False);
            Assert.That(answer.Text, Is.EqualTo("It is sunny."));
        }
    }

    private static ContentStreamChunk TakingBack(int characters, string content = "") => new(content, []) { CharactersTakenBack = characters };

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