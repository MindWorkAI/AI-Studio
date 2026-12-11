using AIStudio.Chat;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks how the chat tells the answer of a model apart from the thinking which the model may open it with.
/// </summary>
/// <remarks>
/// The chat asks with every chunk of an answer whether there is anything to read yet, to tell the user that the
/// model is thinking until then. It must come to the same result as the text which the chat shows.
/// </remarks>
[TestFixture]
public sealed class ThinkTagsTests
{
    [TestCase("", ExpectedResult = false)]
    [TestCase(" \n", ExpectedResult = false)]
    [TestCase("The answer.", ExpectedResult = true)]
    [TestCase("<think>Let me consider", ExpectedResult = false, Description = "An open think block is all thinking.")]
    [TestCase("<think>Let me consider this.</think>", ExpectedResult = false)]
    [TestCase("<think>Let me consider this.</think>\n\n", ExpectedResult = false, Description = "The line breaks after the block are no answer yet.")]
    [TestCase("<think>Let me consider this.</think>\n\nThe answer.", ExpectedResult = true)]
    [TestCase("[THINK]Let me consider", ExpectedResult = false)]
    [TestCase("[THINK]Let me consider this.[/THINK]\n\n", ExpectedResult = false)]
    [TestCase("[THINK]Let me consider this.[/THINK]\n\nThe answer.", ExpectedResult = true)]
    public bool TellsWhetherThereIsAnythingToRead(string text) => text.HasTextBeyondThinkTags;

    [TestCase("", ExpectedResult = "")]
    [TestCase("The answer.", ExpectedResult = "The answer.")]
    [TestCase("<think>Let me consider", ExpectedResult = "")]
    [TestCase("<think>Let me consider this.</think>\n\nThe answer.", ExpectedResult = "\n\nThe answer.")]
    public string KeepsOnlyWhatFollowsTheThinkBlock(string text) => text.RemoveThinkTags();

    [TestCase("<think>Let me see.</think>\n\nThe answer.", TestName = "DeepSeek, Qwen, GLM, Kimi K2, and others")]
    [TestCase("\n\n<think>Let me see.</think>\n\nThe answer.", TestName = "A blank line before the thinking")]
    [TestCase("[THINK]Let me see.[/THINK]The answer.", TestName = "Mistral")]
    [TestCase("<|START_THINKING|>Let me see.<|END_THINKING|>\nThe answer.", TestName = "Command A of Cohere")]
    [TestCase("◁think▷Let me see.◁/think▷The answer.", TestName = "Older versions of Kimi")]
    [TestCase("<|channel>thought\nLet me see.<channel|>The answer.", TestName = "Gemma 4")]
    [TestCase("<think>First.</think>\n<think>Second.</think>\nThe answer.", TestName = "Several blocks of thinking")]
    [TestCase("[THINK]First.[/THINK]\n\n[THINK]Second.[/THINK]\n\nThe answer.", TestName = "Mistral after a round of tool calls")]
    [TestCase("<|channel|>analysis<|message|>Let me see.<|end|><|start|>assistant<|channel|>final<|message|>The answer.<|return|>", TestName = "gpt-oss in the Harmony format")]
    [TestCase("<|start|>assistant<|channel|>analysis<|message|>Let me see.<|end|><|start|>assistant<|channel|>final<|message|>The answer.<|end|>\n", TestName = "gpt-oss with the start of its message")]
    [TestCase("Let me see.\n</think>\n\nThe answer.", TestName = "Only the closing marker, since Qwen 3.5")]
    [TestCase("First.\n</think>\n\nI look it up.\n\nSecond.\n</think>\n\nThe answer.", TestName = "Only the closing marker, after a round of tool calls")]
    public void OnlyTheAnswerRemains(string text)
    {
        Assert.That(text.RemoveThinkTags().Trim(), Is.EqualTo("The answer."));
    }

    [TestCase("<think>Still thinking")]
    [TestCase("  <think>Still thinking")]
    [TestCase("[THINK]Still thinking")]
    [TestCase("[THINK]First.[/THINK]\n\n[THINK]Still thinking", TestName = "Mistral, still thinking after a round of tool calls")]
    [TestCase("<|channel|>analysis<|message|>Still thinking")]
    [TestCase("<|start|>assistant<|channel|>analysis<|message|>Still thinking")]
    public void AModelWhichIsStillThinkingShowsNothing(string text)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text.RemoveThinkTags(), Is.Empty);
            Assert.That(text.HasTextBeyondThinkTags, Is.False);
        }
    }

    [TestCase("The answer.")]
    [TestCase("Models write <think> before and </think> after their thinking.", TestName = "An answer which explains the markers")]
    [TestCase("Models write\n<think>\nbefore and\n</think>\nafter their thinking.", TestName = "An answer which explains the markers on lines of their own")]
    [TestCase("Qwen ends its thinking with </think>.", TestName = "An answer which mentions the closing marker")]
    [TestCase("The answer.\n<think>Afterthought.</think>", TestName = "Thinking in the middle of an answer")]
    [TestCase("Here is my thought process: none. Here is my response: the answer.", TestName = "Thinking in plain text, as Granite writes it")]
    [TestCase("gpt-oss starts its answer with <|channel|>final<|message|> and ends it with <|return|>.", TestName = "An answer which quotes the Harmony markers")]
    [TestCase("Mistral ends its thinking with [/THINK], Gemma 4 with <channel|>.", TestName = "An answer which quotes other closing markers")]
    public void AnAnswerWithoutLeadingThinkingStaysAsItIs(string text)
    {
        Assert.That(text.RemoveThinkTags(), Is.SameAs(text));
    }

    [Test]
    public void AnAnswerWithoutThinkBlockIsNotCopied()
    {
        const string ANSWER = "The answer.";
        Assert.That(ANSWER.RemoveThinkTags(), Is.SameAs(ANSWER), "The chat removes the think tags with every render of a streamed answer.");
    }
}