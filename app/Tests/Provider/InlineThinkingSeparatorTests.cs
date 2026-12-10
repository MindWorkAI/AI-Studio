using AIStudio.Provider;
using AIStudio.Tools;

namespace AIStudio.Tests.Provider;

/// <summary>
/// Checks that the thinking which a server leaves in the answer of a model never reaches the text of the answer.
/// </summary>
/// <remarks>
/// A stream cuts its text wherever it likes, also in the middle of a marker. Every format is therefore checked once
/// as a whole and once as one chunk per character, the worst cut a stream can make.
/// </remarks>
[TestFixture]
public sealed class InlineThinkingSeparatorTests
{
    private const string ANSWER = "The answer.";

    [TestCase("<think>Let me see.</think>\n\nThe answer.", TestName = "DeepSeek, Qwen, GLM, Kimi K2, and others")]
    [TestCase("\n\n<think>Let me see.</think>\n\nThe answer.", TestName = "A blank line before the thinking")]
    [TestCase("[THINK]Let me see.[/THINK]The answer.", TestName = "Mistral")]
    [TestCase("<|START_THINKING|>Let me see.<|END_THINKING|>\nThe answer.", TestName = "Command A of Cohere")]
    [TestCase("◁think▷Let me see.◁/think▷The answer.", TestName = "Older versions of Kimi")]
    [TestCase("<|channel>thought\nLet me see.<channel|>The answer.", TestName = "Gemma 4")]
    [TestCase("<think>First.</think>\n<think>Second.</think>\nThe answer.", TestName = "Several blocks of thinking")]
    [TestCase("<|channel|>analysis<|message|>Let me see.<|end|><|start|>assistant<|channel|>final<|message|>The answer.<|return|>", TestName = "gpt-oss in the Harmony format")]
    [TestCase("<|start|>assistant<|channel|>analysis<|message|>Let me see.<|end|><|start|>assistant<|channel|>final<|message|>The answer.<|end|>\n", TestName = "gpt-oss with the start of its message")]
    public void OnlyTheAnswerRemains(string message)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(Separate(message)), Is.EqualTo(ANSWER), "The message as one chunk.");
            Assert.That(TextOf(Separate(OneChunkPerCharacter(message))), Is.EqualTo(ANSWER), "The message cut into single characters.");
        }
    }

    [TestCase("<think>Still thinking")]
    [TestCase("[THINK]Still thinking[/THI")]
    [TestCase("<|channel|>analysis<|message|>Still thinking")]
    public void AModelWhichIsStillThinkingWritesNothing(string message)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(Separate(message)), Is.Empty);
            Assert.That(TextOf(Separate(OneChunkPerCharacter(message))), Is.Empty);
        }
    }

    [TestCase("The answer.")]
    [TestCase("[1] The first source.", TestName = "An answer which starts like a marker")]
    [TestCase("<b>The answer.</b>", TestName = "An answer which starts with markup")]
    [TestCase("\n\nThe answer.", TestName = "White space in front of an answer without thinking")]
    [TestCase("The answer.\n<think>Afterthought.</think>", TestName = "Thinking in the middle of an answer")]
    [TestCase("[", TestName = "An answer which only looks like the beginning of a marker")]
    public void AnAnswerWithoutLeadingThinkingStaysAsItIs(string message)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(Separate(message)), Is.EqualTo(message));
            Assert.That(TextOf(Separate(OneChunkPerCharacter(message))), Is.EqualTo(message));
        }
    }

    [Test]
    public void ThinkingSaysThatTheModelReasonsUntilTheAnswerStarts()
    {
        var chunks = Separate("[TH", "INK]Let me", " see.[/TH", "INK]\n\nThe ", "answer.");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(chunks.Select(chunk => chunk.IsReasoning), Is.EqualTo(new[] { false, true, true, false, false }), "Only the chunks of thinking say so; the first chunk may still become anything.");
            Assert.That(TextOf(chunks), Is.EqualTo(ANSWER));
        }
    }

    [Test]
    public void AChunkOfThinkingKeepsItsSourcesAndUsage()
    {
        var source = new Source("Handbook", "https://example.org/handbook", SourceOrigin.RAG);
        var separator = new InlineThinkingSeparator();
        var separated = separator.Separate(new ContentStreamChunk("[THINK]Let me see.", [source], TokenUsage.Of(42)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(separated.Content, Is.Empty);
            Assert.That(separated.IsReasoning, Is.True);
            Assert.That(separated.Sources, Is.EqualTo(new[] { source }));
            Assert.That(separated.Usage, Is.EqualTo(TokenUsage.Of(42)));
        }
    }

    [Test]
    public void AChunkWithoutThinkingIsNotCopied()
    {
        var separator = new InlineThinkingSeparator();
        var first = new ContentStreamChunk("The ", []);
        var second = new ContentStreamChunk("answer.", []);
        var reasoning = new ContentStreamChunk(string.Empty, []) { IsReasoning = true };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(separator.Separate(reasoning), Is.SameAs(reasoning), "The reasoning of a provider which separates it passes as it is.");
            Assert.That(separator.Separate(first), Is.SameAs(first));
            Assert.That(separator.Separate(second), Is.SameAs(second), "Most chunks of an answer are answer only, and they pass as they are.");
            Assert.That(separator.Complete(), Is.Null);
        }
    }

    private static string[] OneChunkPerCharacter(string message) => message.Select(character => character.ToString()).ToArray();

    private static string TextOf(IEnumerable<ContentStreamChunk> chunks) => string.Concat(chunks.Select(chunk => chunk.Content));

    private static List<ContentStreamChunk> Separate(params string[] contents)
    {
        var separator = new InlineThinkingSeparator();
        var chunks = contents.Select(content => separator.Separate(new ContentStreamChunk(content, []))).ToList();
        if (separator.Complete() is { } heldBack)
            chunks.Add(heldBack);

        return chunks;
    }
}