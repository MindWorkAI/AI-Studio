using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks that an answer knows when its model thought, step by step, and keeps nothing of what it thought,
/// see ContentText.ThinkingSteps.
/// </summary>
/// <remarks>
/// The text is what gets copied, exported, and sent with the next request. It has to stay exactly as it
/// arrived, whatever the stream says about the thinking.
/// </remarks>
[TestFixture]
public sealed class ThinkingStepsTests
{
    private const string MODEL_ID = "model";

    [Test]
    public void ThinkingBeforeTheTextIsOneStep()
    {
        var answer = new ContentText();
        Apply(answer, Thought("Let me "), Thought("see."));
        var isThinkingBeforeTheText = answer.IsThinking;
        Apply(answer, Text("The answer."));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Text, Is.EqualTo("The answer."), "The text holds the answer alone.");
            Assert.That(answer.ThinkingSteps, Has.Count.EqualTo(1), "The pieces of one thought make one step.");
            Assert.That(isThinkingBeforeTheText, Is.True, "Until the text starts, the model is thinking.");
            Assert.That(answer.IsThinking, Is.False, "Once it writes, it is not anymore.");
        }
    }

    [Test]
    public void ThinkingWhichTheProviderKeepsToItselfIsAStepAsWell()
    {
        var answer = new ContentText();
        Apply(answer, HiddenThinking(), HiddenThinking(), Text("The answer."));

        Assert.That(answer.ThinkingSteps, Has.Count.EqualTo(1), "A provider which shares no thoughts still says that the model thinks.");
    }

    [Test]
    public void AToolCallBetweenThinkingStartsAnotherStep()
    {
        var answer = new ContentText();
        Apply(answer, Thought("Which tool?"));
        answer.ToolInvocations.Add(new ToolInvocationTrace { Order = 1, ToolId = "web_search" });
        Apply(answer, Thought("The result says it."), Text("The answer."));

        Assert.That(answer.ThinkingSteps.Select(step => step.ToolCallsBefore), Is.EqualTo(new[] { 0, 1 }), "Each step knows its place among the calls.");
    }

    [Test]
    public void TextBetweenThinkingStartsAnotherStep()
    {
        var answer = new ContentText();
        Apply(answer, Thought("First."), Text("Let me look that up."), Thought("Second."));

        Assert.That(answer.ThinkingSteps, Has.Count.EqualTo(2));
    }

    [Test]
    public void ThinkTagsAtTheStartAreAStep()
    {
        //
        // Some models write their thoughts into the text. The text keeps them until the answer is
        // complete, as it always did, see RemoveThinkTags; the step follows the tags meanwhile:
        //
        var answer = new ContentText();
        Apply(answer, Text("<think>Weigh"), Text("ing it.</th"));
        var isThinkingWhileTheTagCloses = answer.IsThinking;
        Apply(answer, Text("ink>\n\nThe answer."));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isThinkingWhileTheTagCloses, Is.True, "Until the tag is closed, the model is thinking.");
            Assert.That(answer.ThinkingSteps, Has.Count.EqualTo(1));
            Assert.That(answer.IsThinking, Is.False, "Once the tag is closed, the model writes.");
            Assert.That(answer.Text, Is.EqualTo("<think>Weighing it.</think>\n\nThe answer."), "The text stays as it arrived.");
            Assert.That(answer.Text.RemoveThinkTags().Trim(), Is.EqualTo("The answer."), "And loses the thought once the answer is complete, as it always did.");
        }
    }

    [Test]
    public void BlankThoughtsAreNoThinking()
    {
        //
        // A server whose model has its thinking switched off may still send the blank lines of an empty
        // thought. The model does not think, so the answer must not say so:
        //
        var answer = new ContentText();
        Apply(answer, Thought("\n\n"), Text("The answer."));

        Assert.That(answer.ThinkingSteps, Is.Empty);
    }

    [Test]
    public void AnEmptyPairOfThinkTagsIsNoThinking()
    {
        var answer = new ContentText();
        Apply(answer, Text("<think>\n"), Text("\n</th"));
        var isThinkingWhileTheTagCloses = answer.IsThinking;
        Apply(answer, Text("ink>\n\nThe answer."));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isThinkingWhileTheTagCloses, Is.False, "Blank lines between the tags are no thought.");
            Assert.That(answer.ThinkingSteps, Is.Empty, "Neither is the pair of tags itself.");
        }
    }

    [Test]
    public void ThinkTagsWithinTheTextAreNoStep()
    {
        var answer = new ContentText();
        Apply(answer, Text("Models such as Qwen write "), Text("<think> before their thoughts."));

        Assert.That(answer.ThinkingSteps, Is.Empty, "Only tags at the start of the text hold thoughts.");
    }

    [Test]
    public void ACopiedAnswerKeepsItsSteps()
    {
        var answer = new ContentText();
        Apply(answer, Thought("Let me see."), Text("The answer."));

        var copy = (ContentText)answer.DeepClone();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(copy.ThinkingSteps, Is.EqualTo(answer.ThinkingSteps), "The copy holds the same steps.");
            Assert.That(copy.ThinkingSteps, Is.Not.SameAs(answer.ThinkingSteps), "But not the same list.");
        }
    }

    [Test]
    public void AStepOfThinkingKnowsWhereInTheTextItBegan()
    {
        const string BEFORE_THE_THOUGHT = "Let me check the wiki.";
        var answer = new ContentText();
        Apply(answer, Text(BEFORE_THE_THOUGHT));
        answer.ToolInvocations.Add(new ToolInvocationTrace { Order = 1, ToolId = "web_search" });
        Apply(answer, Thought("The wiki says it."), Text("\n\nThe answer."));

        Assert.That(answer.ThinkingSteps.Select(step => (step.ToolCallsBefore, step.TextLength)), Is.EqualTo(new[] { (1, BEFORE_THE_THOUGHT.Length) }), "The step stands after the call and after the text before it.");
    }

    [Test]
    public void AToolWhichStartsEndsTheThinking()
    {
        var answer = new ContentText();
        Apply(answer, Thought("Which tool?"));
        answer.ToolRuntimeStatus = new ToolRuntimeStatus { IsRunning = true, ToolNames = ["Web search"] };
        var isToolRunningBeforeItsCall = answer.IsToolRunning;
        answer.ToolInvocations.Add(new ToolInvocationTrace { Order = 1, ToolId = "web_search" });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.IsThinking, Is.False, "The model does not think while its tool runs.");
            Assert.That(isToolRunningBeforeItsCall, Is.True, "The tool shows as running.");
            Assert.That(answer.IsToolRunning, Is.False, "Until its call takes its place.");
        }
    }

    [Test]
    public void TheTextBeforeAToolCallIsNoted()
    {
        const string BEFORE_THE_CALL = "Let me check the wiki.";
        var answer = new ContentText();
        Apply(answer, Text(BEFORE_THE_CALL));
        answer.ToolInvocations.Add(new ToolInvocationTrace { Order = 1, ToolId = "web_search" });
        Apply(answer, Text("\n\n"), Text("The answer."));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.ToolCallTextLengths, Is.EqualTo(new[] { BEFORE_THE_CALL.Length }), "What stands before the call is what the model wrote before it.");
            Assert.That(answer.Text, Is.EqualTo(BEFORE_THE_CALL + "\n\nThe answer."), "The text stays complete.");
        }
    }

    [Test]
    public void CompletingTheTextMovesTheNotedLengthsAlong()
    {
        var answer = new ContentText();
        Apply(answer, Text("<think>Hmm.</think>\n\nLet me check."));
        answer.ToolInvocations.Add(new ToolInvocationTrace { Order = 1, ToolId = "web_search" });
        Apply(answer, Thought("The wiki says it."), Text("\n\nThe answer.  "));
        answer.CompleteText();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Text, Is.EqualTo("Let me check.\n\nThe answer."), "The think tags and the blank space around the text go, as they always did.");
            Assert.That(answer.ToolCallTextLengths, Is.EqualTo(new[] { "Let me check.".Length }), "The noted length still ends where the model called the tool.");
            Assert.That(answer.ThinkingSteps.Select(step => step.TextLength), Is.EqualTo(new[] { 0, "Let me check.".Length }), "The steps of thinking keep their places in the text as well.");
        }
    }

    [Test]
    public void CompletingTheTextDropsTheNotesTheModelWroteItself()
    {
        var note = $"{ToolCallHistoryNote.START_TAG}\nTool calls:\n- web_search {{\"query\":\"wiki\"}}\n{ToolCallHistoryNote.END_TAG}";
        var answer = new ContentText();
        Apply(answer, Text($"{note}\n\nLet me check."));
        answer.ToolInvocations.Add(new ToolInvocationTrace { Order = 1, ToolId = "web_search" });
        Apply(answer, Text($"\n\n{note}\n\nThe answer."), Thought("Anything else?"), Text($"\n\n{ToolCallHistoryNote.START_TAG}\nTool calls:"));
        answer.CompleteText();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Text, Does.Not.Contain(ToolCallHistoryNote.START_TAG), "A note the model wrote is no part of its answer, not even one it never closed.");
            Assert.That(answer.Text, Does.StartWith("Let me check."), "An answer which started with a note no longer shows as a code block of HTML.");
            Assert.That(answer.Text, Does.EndWith("The answer."));
            Assert.That(answer.ToolCallTextLengths, Is.EqualTo(new[] { "Let me check.".Length }), "The noted length still ends where the model called the tool.");
            Assert.That(answer.ThinkingSteps.Single().TextLength, Is.EqualTo(answer.Text.Length), "The step of thinking keeps its place at the end of the text.");
        }
    }

    private static void Apply(ContentText answer, params ContentStreamChunk[] chunks)
    {
        foreach (var chunk in chunks)
            answer.ApplyStreamChunk(chunk, MODEL_ID, 1);
    }

    private static ContentStreamChunk Thought(string thought) => new(string.Empty, []) { Reasoning = thought };

    private static ContentStreamChunk HiddenThinking() => new(string.Empty, []) { IsThinking = true };

    private static ContentStreamChunk Text(string text) => new(text, []);
}