using AIStudio.Chat;
using AIStudio.Tools;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks that a copy of a chat up to a message holds exactly the chat up to that message, see
/// WorkspaceBehaviour.KeepMessagesUpTo.
/// </summary>
[TestFixture]
public sealed class ContinueInCopyTests
{
    private static readonly DateTimeOffset START = new(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);

    [Test]
    public void TheCopyEndsWithTheChosenMessage()
    {
        var chosenAnswer = Block(ChatRole.AI, "First answer", 2);
        var original = Chat(Block(ChatRole.USER, "First question", 1), chosenAnswer, Block(ChatRole.USER, "Second question", 3), Block(ChatRole.AI, "Second answer", 4));
        var copy = CopyOf(original);

        WorkspaceBehaviour.KeepMessagesUpTo(copy, original, chosenAnswer.Content!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Texts(copy), Is.EqualTo(new[] { "First question", "First answer" }), "The copy holds the chat up to the chosen message.");
            Assert.That(Texts(original), Has.Length.EqualTo(4), "The original stays whole.");
        }
    }

    [Test]
    public void ACopyFromAPromptPutsThePromptIntoTheComposer()
    {
        var chosenPrompt = Block(ChatRole.USER, "Second question", 3);
        var original = Chat(Block(ChatRole.USER, "First question", 1), Block(ChatRole.AI, "First answer", 2), chosenPrompt, Block(ChatRole.AI, "Second answer", 4));
        original.Draft.SetText("What the original waits with");
        var copy = CopyOf(original);

        WorkspaceBehaviour.KeepMessagesUpTo(copy, original, chosenPrompt.Content!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Texts(copy), Is.EqualTo(new[] { "First question", "First answer" }), "The copy ends with the answer before the prompt.");
            Assert.That(copy.Draft.Text, Is.EqualTo("Second question"), "The prompt waits in the composer of the copy, to be changed and sent again.");
            Assert.That(original.Draft.Text, Is.EqualTo("What the original waits with"), "The original keeps its own.");
            Assert.That(Texts(original), Has.Length.EqualTo(4), "And all of its messages.");
        }
    }

    [Test]
    public void TheLastRetrievalGoesWithTheLaterMessages()
    {
        var chosenAnswer = Block(ChatRole.AI, "First answer", 2);
        var original = Chat(Block(ChatRole.USER, "First question", 1), chosenAnswer, Block(ChatRole.USER, "Second question", 3), Block(ChatRole.AI, "Second answer", 4));
        original.AugmentedData = "Passages of the second retrieval";
        var copy = CopyOf(original);

        WorkspaceBehaviour.KeepMessagesUpTo(copy, original, chosenAnswer.Content!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(copy.AugmentedData, Is.Empty, "It describes the last retrieval, not a certain message, as for a rollback.");
            Assert.That(original.AugmentedData, Is.Not.Empty, "The original keeps its own.");
        }
    }

    [Test]
    public void ACopyFromTheLastMessageIsTheWholeChat()
    {
        var lastAnswer = Block(ChatRole.AI, "First answer", 2);
        var original = Chat(Block(ChatRole.USER, "First question", 1), lastAnswer);
        original.AugmentedData = "Passages of the retrieval";
        var copy = CopyOf(original);

        WorkspaceBehaviour.KeepMessagesUpTo(copy, original, lastAnswer.Content!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Texts(copy), Is.EqualTo(new[] { "First question", "First answer" }));
            Assert.That(copy.AugmentedData, Is.Not.Empty, "Nothing was cut, so nothing is reset.");
        }
    }

    private static ChatThread Chat(params ContentBlock[] blocks) => new() { Blocks = [..blocks] };

    private static ChatThread CopyOf(ChatThread original) => original with
    {
        Blocks = [..original.Blocks.Select(block => block.DeepClone())],
    };

    private static ContentBlock Block(ChatRole role, string text, int minute) => new()
    {
        Time = START.AddMinutes(minute),
        ContentType = ContentType.TEXT,
        Content = new ContentText { Text = text },
        Role = role,
    };

    private static string[] Texts(ChatThread thread) => thread.Blocks.OrderBy(x => x.Time).Select(x => ((ContentText)x.Content!).Text).ToArray();
}