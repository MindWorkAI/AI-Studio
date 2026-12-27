using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tools;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks how the files a tool hands over, such as a whole document, reach the question of the answer.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class AttachmentsFromToolsTests
{
    private const string ADDRESS = "https://example.org/papers/attention.pdf";

    private string? previousDataDirectory;
    private string testDirectory = string.Empty;

    [SetUp]
    public void PrepareDataDirectory()
    {
        // The data directory is static state of the whole application, which is why this fixture does not run alongside others:
        this.previousDataDirectory = SettingsManager.DataDirectory;
        this.testDirectory = Path.Combine(Path.GetTempPath(), $"ai-studio-attachments-from-tools-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this.testDirectory);
        SettingsManager.DataDirectory = this.testDirectory;

        // A tool stages its files in the temporary folder below the data directory:
        TemporaryFiles.Initialize(this.testDirectory, NullLogger.Instance);
    }

    [TearDown]
    public void RemoveDataDirectory()
    {
        SettingsManager.DataDirectory = this.previousDataDirectory;
        TemporaryFiles.Initialize(TestHost.DATA_DIRECTORY, NullLogger.Instance);

        try
        {
            Directory.Delete(this.testDirectory, true);
        }
        catch (IOException)
        {
            // A temporary directory we could not remove says nothing about the code under test.
        }
    }

    [Test]
    public void TheQuestionOfTheAnswerGetsTheAttachments()
    {
        var firstQuestion = Text("What is attention?");
        var question = Text("Summarize the paper.");
        var answer = Text("The paper says ...");
        var chat = Chat(Block(ChatRole.USER, firstQuestion), Block(ChatRole.AI, Text("Attention is ...")), Block(ChatRole.USER, question), Block(ChatRole.AI, answer));
        var document = Document(ADDRESS);

        var leftOut = chat.AttachToQuestion(answer, [document]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(leftOut, Is.Empty);
            Assert.That(question.FileAttachments, Is.EqualTo(new[] { document }));
            Assert.That(firstQuestion.FileAttachments, Is.Empty, "An earlier question did not lead to the call.");
            Assert.That(answer.FileAttachments, Is.Empty, "The question is what the chat sends with every later request.");
        }
    }

    [Test]
    public void WithoutItsAnswerTheLastQuestionGetsThem()
    {
        // An answer which stayed empty when the user stopped it is gone:
        var question = Text("Summarize the paper.");
        var chat = Chat(Block(ChatRole.USER, question));

        chat.AttachToQuestion(Text(string.Empty), [Document(ADDRESS)]);

        Assert.That(question.FileAttachments, Has.Count.EqualTo(1));
    }

    [Test]
    public void ADocumentFromAnAddressTheChatHoldsAlreadyIsLeftOut()
    {
        var earlierQuestion = Text("Read the paper.");
        earlierQuestion.FileAttachments.Add(Document("https://EXAMPLE.org/papers/attention.pdf"));
        var question = Text("And its conclusion?");
        var answer = Text(string.Empty);
        var chat = Chat(Block(ChatRole.USER, earlierQuestion), Block(ChatRole.AI, Text("Done.")), Block(ChatRole.USER, question), Block(ChatRole.AI, answer));
        var again = Document($"{ADDRESS}#conclusion");

        var leftOut = chat.AttachToQuestion(answer, [again]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(leftOut, Is.EqualTo(new[] { again }), "A server gets asked for the same, so the chat would send the same document twice.");
            Assert.That(question.FileAttachments, Is.Empty);
        }
    }

    [Test]
    public void TwoDocumentsFromOneAddressAreAttachedOnce()
    {
        var question = Text("Compare both papers.");
        var answer = Text(string.Empty);
        var chat = Chat(Block(ChatRole.USER, question), Block(ChatRole.AI, answer));
        var first = Document(ADDRESS);
        var second = Document(ADDRESS);
        var other = Document("https://example.org/papers/transformers.pdf");

        var leftOut = chat.AttachToQuestion(answer, [first, second, other]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(leftOut, Is.EqualTo(new[] { second }));
            Assert.That(question.FileAttachments, Is.EqualTo(new[] { first, other }));
        }
    }

    [Test]
    public void TheQuestionGetsANewListOfAttachments()
    {
        var mine = new FileAttachment(FileAttachmentType.DOCUMENT, "notes.txt", "/tmp/notes.txt", 12);
        var question = Text("Summarize the paper.");
        question.FileAttachments.Add(mine);
        var formerList = question.FileAttachments;
        var answer = Text(string.Empty);
        var chat = Chat(Block(ChatRole.USER, question), Block(ChatRole.AI, answer));

        chat.AttachToQuestion(answer, [Document(ADDRESS)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(question.FileAttachments, Is.Not.SameAs(formerList), "The chat may render the former list meanwhile.");
            Assert.That(formerList, Is.EqualTo(new[] { mine }));
            Assert.That(question.FileAttachments, Has.Count.EqualTo(2));
            Assert.That(question.FileAttachments[0], Is.EqualTo(mine), "The attachments of the user stay in front.");
        }
    }

    [Test]
    public void WithoutAQuestionEveryAttachmentIsLeftOut()
    {
        var answer = Text(string.Empty);
        var chat = Chat(Block(ChatRole.AI, answer));
        var document = Document(ADDRESS);

        Assert.That(chat.AttachToQuestion(answer, [document]), Is.EqualTo(new[] { document }));
    }

    [Test]
    public void EachAttachmentAnAnswerKeepsIsTakenOnce()
    {
        var answer = Text(string.Empty);
        var first = Document(ADDRESS);
        var second = Document("https://example.org/papers/transformers.pdf");
        answer.KeepAttachmentsFromTools([first]);
        answer.KeepAttachmentsFromTools([second]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.TakeAttachmentsFromTools(), Is.EqualTo(new[] { first, second }));
            Assert.That(answer.TakeAttachmentsFromTools(), Is.Empty);
        }
    }

    [Test]
    public void TheAnswerKeepsWhatAToolHandedOver()
    {
        var answer = Text(string.Empty);
        var context = Context(new ChatThread { ChatId = Guid.NewGuid() }, answer);
        var document = Document(ADDRESS);

        context.KeepAttachmentsFromTools([document]);

        Assert.That(answer.TakeAttachmentsFromTools(), Is.EqualTo(new[] { document }));
    }

    [Test]
    public async Task WithoutAnAnswerTheFilesAToolHandedOverGo()
    {
        // As in an assistant, which nobody would take them from:
        var stagedPath = Path.Combine(TemporaryFiles.CreateDirectory(), $"{Guid.NewGuid():N}.pdf");
        await File.WriteAllTextAsync(stagedPath, "%PDF-1.7 attention");
        var staged = Document(ADDRESS) with { FilePath = stagedPath, IsStaged = true };
        var context = Context(new ChatThread { ChatId = Guid.NewGuid() }, null);

        context.KeepAttachmentsFromTools([staged]);

        Assert.That(File.Exists(stagedPath), Is.False);
    }

    [Test]
    public void AResultWhichAttachesADocumentCountsNotAgainstTheBudgetOfTheResults()
    {
        var whole = new string('d', 500_000);
        var trace = new ToolInvocationTrace { ToolId = "read_web_page", ToolName = "Read Web Page" };

        var attached = new ToolCallOutcome(whole, trace) { Attachments = [Document(ADDRESS)] };
        var cut = new ToolCallOutcome(whole[..80_000], trace);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(attached.ResultBudgetCharacters, Is.Zero, "The tool measured it against the room left in the context window.");
            Assert.That(cut.ResultBudgetCharacters, Is.EqualTo(80_000));
        }
    }

    [TestCase(ADDRESS, true)]
    [TestCase("https://EXAMPLE.org/papers/attention.pdf#page=3", true)]
    [TestCase("https://example.org/papers/attention.pdf?version=2", false)]
    public void TheChatFindsTheDocumentItHoldsForAnAddress(string address, bool expected)
    {
        var question = Text("Summarize the paper.");
        question.FileAttachments = [Document(ADDRESS)];
        var chat = Chat(Block(ChatRole.USER, question), Block(ChatRole.AI, Text("The paper says ...")));

        Assert.That(chat.FindLoadedWebDocument(new Uri(address)) is not null, Is.EqualTo(expected), "Only what a server never sees may differ.");
    }

    [Test]
    public void ADocumentWhoseTextIsGoneIsNotFound()
    {
        // Neither its file nor its stored text is left:
        var question = Text("Summarize the paper.");
        question.FileAttachments = [Document(ADDRESS) with { ProvenanceId = null }];
        var chat = Chat(Block(ChatRole.USER, question));

        Assert.That(chat.FindLoadedWebDocument(new Uri(ADDRESS)), Is.Null, "Nothing of it reaches the model anymore, so it has to be loaded again.");
    }

    private static ContentText Text(string text) => new() { Text = text };

    private static ContentBlock Block(ChatRole role, ContentText content) => new() { ContentType = ContentType.TEXT, Role = role, Content = content };

    private static ChatThread Chat(params ContentBlock[] blocks) => new() { ChatId = Guid.NewGuid(), Blocks = [..blocks] };

    private static ManagedWebDocumentAttachment Document(string address) => new("attention-0001.pdf", "/data/tmp/attention.pdf", 2_048, address, "attention", true) { ProvenanceId = Guid.NewGuid() };

    private static ToolCallingLoopContext Context(ChatThread chat, ContentText? answer) => new()
    {
        ChatThread = chat,
        Offer = ToolOffer.EMPTY,
        ToolExecutor = new(null!, null!, null!, NullLogger<ToolExecutor>.Instance),
        Provider = new NoProvider(),
        CurrentAssistantContent = answer,
        ProviderInstanceName = "Test provider",
        ProviderType = LLMProviders.NONE,
        ModelId = "test-model",
    };
}