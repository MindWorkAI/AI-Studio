using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Tools.ImageDescriptions;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks what a conversation is counted as costing before it is sent.
/// </summary>
/// <remarks>
/// The number under the input field used to count the sentence being typed and nothing else, which
/// answers a question nobody asks: what decides whether the next message fits is everything that
/// travels with it. So what is collected here has to be what the message builder actually sends --
/// no more, because a number which counts something that stays behind is wrong in the direction
/// that makes a person stop writing.
///
/// Beyond the messages, a request carries the schema of every tool the model may call, and, while
/// it runs, everything those tools have returned so far. Both are invisible on the screen, and the
/// second one is where a window fills up fastest.
/// </remarks>
[TestFixture]
public sealed class ConversationPartsTests
{
    private static readonly AttachedImageCheck SENT_THEMSELVES = new(ImageDelivery.NATIVE, AttachedImageIssue.NONE, AIStudio.Settings.Provider.NONE);
    private static readonly AttachedImageCheck DESCRIBED = new(ImageDelivery.DESCRIBED, AttachedImageIssue.NONE, AIStudio.Settings.Provider.NONE);

    private string directory = string.Empty;

    [SetUp]
    public void CreateFiles()
    {
        this.directory = Path.Combine(Path.GetTempPath(), $"ai-studio-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this.directory);
    }

    [TearDown]
    public void RemoveFiles()
    {
        if (Directory.Exists(this.directory))
            Directory.Delete(this.directory, true);
    }

    [Test]
    public void TheWholeConversationCountsAndNotOnlyWhatIsBeingTyped()
    {
        var thread = new ChatThread
        {
            SystemPrompt = "You are helpful.",
            Blocks =
            [
                Block("What is the capital of France?"),
                Block("Paris."),
            ],
        };

        var parts = ConversationParts.Of(thread, "You are helpful.", "And of Italy?", null, imageCheck: SENT_THEMSELVES, toolDefinitions: null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parts.Texts, Is.EqualTo(new[] { "You are helpful.", "What is the capital of France?", "Paris." }));
            Assert.That(parts.DraftText, Is.EqualTo("And of Italy?"));
            Assert.That(parts.GrowingTexts, Is.Empty, "The draft is a part of its own, and it stands nowhere else.");
        }
    }

    [Test]
    public void WhatIsStillBeingWrittenIsKeptApartFromWhatStands()
    {
        //
        // Both cost the same and both are counted. They are kept apart because of what happens
        // afterwards: a message which stands says the same thing forever and its count is worth
        // remembering, while the answer being streamed is a different text three seconds later.
        //
        var streaming = Block("The answer so far");
        ((ContentText)streaming.Content!).IsStreaming = true;
        var thread = new ChatThread { Blocks = [Block("A question."), streaming] };

        var parts = ConversationParts.Of(thread, string.Empty, "a draft", null, imageCheck: SENT_THEMSELVES, toolDefinitions: null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parts.Texts, Is.EqualTo(new[] { "A question." }));
            Assert.That(parts.GrowingTexts, Is.EqualTo(new[] { "The answer so far" }));
            Assert.That(parts.DraftText, Is.EqualTo("a draft"));
        }
    }

    [Test]
    public void AnEarlierAnswerCountsWithTheNoteOfTheToolsItUsed()
    {
        var answer = new ContentText
        {
            Text = "The page describes the travel rules.",
            ToolInvocations = [new ToolInvocationTrace { Order = 1, ToolId = "read_web_page", Status = ToolInvocationTraceStatus.SUCCESS, WasExecuted = true, Arguments = new() { ["url"] = "https://example.org/travel" }, ArgumentsJson = """{"url":"https://example.org/travel"}""" }],
        };

        var time = new DateTimeOffset(2026, 11, 5, 14, 32, 0, TimeSpan.Zero);
        var thread = new ChatThread { Blocks = [new ContentBlock { Role = ChatRole.AI, ContentType = ContentType.TEXT, Content = answer, Time = time }] };

        var parts = ConversationParts.Of(thread, string.Empty, string.Empty, null, imageCheck: SENT_THEMSELVES, toolDefinitions: null);

        Assert.That(parts.Texts, Is.EqualTo(new[] { $"{ToolCallHistoryNote.Build(answer, time)}\n\n{answer.Text}" }), "The message builder sends the note in front of the answer.");
    }

    [Test]
    public void AnAnswerWhichIsFinishedStandsLikeAnyOtherMessage()
    {
        var finished = Block("The whole answer.");
        ((ContentText)finished.Content!).IsStreaming = false;

        var parts = ConversationParts.Of(new() { Blocks = [finished] }, string.Empty, string.Empty, null, imageCheck: SENT_THEMSELVES, toolDefinitions: null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parts.Texts, Is.EqualTo(new[] { "The whole answer." }));
            Assert.That(parts.GrowingTexts, Is.Empty);
        }
    }

    [Test]
    public void TheSystemPromptCountedIsTheOneWhichWouldBeSent()
    {
        //
        // Not the one standing in the thread. A chat template may replace it, retrieved data is
        // appended to it, a profile adds a paragraph and the tool policy adds another -- and
        // switching a profile while writing has to move the number, which it cannot do if the
        // thread's own field is what gets counted.
        //
        var thread = new ChatThread { SystemPrompt = "What the person typed." };

        var parts = ConversationParts.Of(thread, "What the request carries.", string.Empty, null, imageCheck: SENT_THEMSELVES, toolDefinitions: null);

        Assert.That(parts.Texts, Is.EqualTo(new[] { "What the request carries." }));
    }

    [Test]
    public void ABlockHiddenFromTheUserStillCosts()
    {
        //
        // Hidden on the screen, not in the request: the message builder sends it like any other
        // block, so its tokens are gone whether or not anybody can see where they went.
        //
        var hidden = Block("An instruction the user does not see.");
        var thread = new ChatThread { Blocks = [new() { ContentType = hidden.ContentType, Role = hidden.Role, Content = hidden.Content, HideFromUser = true }] };

        var parts = ConversationParts.Of(thread, string.Empty, string.Empty, null, imageCheck: SENT_THEMSELVES, toolDefinitions: null);

        Assert.That(parts.Texts, Is.EqualTo(new[] { "An instruction the user does not see." }));
    }

    [Test]
    public void WithoutAConversationOnlyTheDraftCounts()
    {
        var parts = ConversationParts.Of(null, string.Empty, "Hello", null, imageCheck: SENT_THEMSELVES, toolDefinitions: null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parts.Texts, Is.Empty);
            Assert.That(parts.DraftText, Is.EqualTo("Hello"));
        }
    }

    [TestCase("")]
    [TestCase("   ")]
    public void NothingWrittenIsNothingToCount(string draft)
    {
        var parts = ConversationParts.Of(null, string.Empty, draft, null, imageCheck: SENT_THEMSELVES, toolDefinitions: null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parts.Texts, Is.Empty);
            Assert.That(parts.GrowingTexts, Is.Empty);
            Assert.That(parts.DraftText, Is.Empty);
        }
    }

    [Test]
    public void ABlockWithoutTextIsSkippedBecauseItIsNeverSent()
    {
        //
        // The message builder drops a block whose text is empty, whatever else hangs off it. A
        // count which added that block's attachments would report tokens for a message which is
        // never built.
        //
        var document = this.WriteFile("notes.txt", "some content");
        var empty = Block(string.Empty);
        ((ContentText)empty.Content!).FileAttachments.Add(FileAttachment.FromPath(document));

        var parts = ConversationParts.Of(new() { Blocks = [empty] }, string.Empty, string.Empty, null, imageCheck: SENT_THEMSELVES, toolDefinitions: null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parts.Texts, Is.Empty);
            Assert.That(parts.Documents, Is.Empty);
        }
    }

    [Test]
    public void AttachmentsOfTheConversationAndOfTheComposerBothCount()
    {
        //
        // A document attached three messages ago is sent again with every further message, so it
        // costs its tokens again every time. That is exactly the thing a person cannot see and
        // which this number is for.
        //
        var older = this.WriteFile("older.txt", "older content");
        var draft = this.WriteFile("draft.txt", "draft content");
        var block = Block("Please read this.");
        ((ContentText)block.Content!).FileAttachments.Add(FileAttachment.FromPath(older));

        var parts = ConversationParts.Of(new() { Blocks = [block] }, string.Empty, "And this one.", [FileAttachment.FromPath(draft)], imageCheck: SENT_THEMSELVES, toolDefinitions: null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parts.Documents.Select(document => document.FileName), Is.EqualTo(new[] { "older.txt" }));
            Assert.That(parts.DraftDocuments.Select(document => document.FileName), Is.EqualTo(new[] { "draft.txt" }), "Both count, each in the part it belongs to.");
        }
    }

    [Test]
    public void AnAttachmentWhoseFileIsGoneCountsForNothing()
    {
        //
        // It is not sent either: the message builder reports it as unavailable and leaves it out.
        //
        var attachment = FileAttachment.FromPath(Path.Combine(this.directory, "never-existed.txt"));

        var parts = ConversationParts.Of(null, string.Empty, "Here", [attachment], imageCheck: SENT_THEMSELVES, toolDefinitions: null);

        Assert.That(parts.DraftDocuments, Is.Empty);
    }

    [Test]
    public void ADocumentWithAStoredTextCountsAfterItsFileIsGone()
    {
        //
        // Its stored text goes out whether its file is still there or not, which is how the documents the AI
        // loaded from the web keep counting once their file is removed:
        //
        var webDocument = new ManagedWebDocumentAttachment("paper-0001.pdf", Path.Combine(this.directory, "paper-0001.pdf"), 2_048, "https://example.org/paper.pdf", "paper", false) { ProvenanceId = Guid.NewGuid() };

        var parts = ConversationParts.Of(null, string.Empty, "Here", [webDocument], imageCheck: SENT_THEMSELVES, toolDefinitions: null);

        Assert.That(parts.DraftDocuments, Is.EqualTo(new[] { webDocument }));
    }

    [Test]
    public void ImagesAreCountedSeparatelyFromDocuments()
    {
        var document = this.WriteFile("notes.txt", "content");
        var image = this.WriteFile("photo.png", "not really a png");

        var parts = ConversationParts.Of(null, string.Empty, "Look", [FileAttachment.FromPath(document), FileAttachment.FromPath(image)], imageCheck: SENT_THEMSELVES, toolDefinitions: null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parts.DraftDocuments.Select(entry => entry.FileName), Is.EqualTo(new[] { "notes.txt" }));
            Assert.That(parts.DraftImages, Is.EqualTo(1));
        }
    }

    [Test]
    public void ImagesOfTheConversationAndOfTheDraftAreKeptApart()
    {
        //
        // A provider which reported the conversation so far counted the pictures in it as well,
        // but never the ones which are still waiting in the composer.
        //
        var sent = this.WriteFile("sent.png", "not really a png");
        var waiting = this.WriteFile("waiting.png", "not really a png either");
        var block = Block("Look at this.");
        ((ContentText)block.Content!).FileAttachments.Add(FileAttachment.FromPath(sent));

        var parts = ConversationParts.Of(new() { Blocks = [block] }, string.Empty, "And at this.", [FileAttachment.FromPath(waiting)], imageCheck: SENT_THEMSELVES, toolDefinitions: null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parts.Images, Is.EqualTo(1));
            Assert.That(parts.DraftImages, Is.EqualTo(1));
        }
    }

    [Test]
    public void AModelWhichTakesNoImagesIsSentNoneAndIsToldAboutNone()
    {
        //
        // The message builder leaves the pictures out entirely for such a model, so reporting them
        // as uncounted would tell a person about a cost which is not there.
        //
        var image = this.WriteFile("photo.png", "not really a png");

        var parts = ConversationParts.Of(null, string.Empty, "Look", [FileAttachment.FromPath(image)], imageCheck: AttachedImageCheck.LeftOut(AttachedImageIssue.MODEL_READS_NO_IMAGES), toolDefinitions: null);

        Assert.That(parts.DraftImages, Is.Zero);
    }

    [Test]
    public void ADescribedImageCountsWithItsTexts()
    {
        var path = this.WriteFile("photo.png", "not really a png");
        var block = Block("Look at this.");
        var text = (ContentText)block.Content!;
        text.FileAttachments.Add(FileAttachment.FromPath(path));
        text.RuntimePreparedImages = new(ImageDelivery.DESCRIBED, 1, new Dictionary<string, AttachedImageText> { [path] = new("A red bicycle.", "It is red.") });

        var next = ConversationParts.Of(new() { Blocks = [block] }, string.Empty, string.Empty, null, imageCheck: DESCRIBED, toolDefinitions: null);
        var running = ConversationParts.Of(new() { Blocks = [block] }, string.Empty, string.Empty, null, imageCheck: null, toolDefinitions: null);
        var afterSwitching = ConversationParts.Of(new() { Blocks = [block] }, string.Empty, string.Empty, null, imageCheck: SENT_THEMSELVES, toolDefinitions: null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(next.Texts, Is.EqualTo(new[] { "Look at this.", "A red bicycle.", "It is red." }));
            Assert.That(next.Images, Is.Zero);
            Assert.That(running.Texts, Is.EqualTo(next.Texts), "The messages of a running request say themselves what it sends.");
            Assert.That(afterSwitching.Texts, Is.EqualTo(new[] { "Look at this." }));
            Assert.That(afterSwitching.Images, Is.EqualTo(1), "The next request sends the image itself.");
        }
    }

    [Test]
    public void AnImageWithStoredTextsCountsLikeADocument()
    {
        // The texts go along whether the file is still there or not, and also when no model describes further images:
        var stored = new FileAttachmentImage("photo.png", Path.Combine(this.directory, "gone.png"), 12) { ProvenanceId = Guid.NewGuid(), AnswerProvenanceId = Guid.NewGuid() };
        var block = Block("Look at this.");
        ((ContentText)block.Content!).FileAttachments.Add(stored);
        var thread = new ChatThread { Blocks = [block] };

        var described = ConversationParts.Of(thread, string.Empty, string.Empty, [stored], imageCheck: DESCRIBED, toolDefinitions: null);
        var withoutModel = ConversationParts.Of(thread, string.Empty, string.Empty, null, imageCheck: AttachedImageCheck.LeftOut(AttachedImageIssue.NO_DESCRIBING_MODEL), toolDefinitions: null);
        var switchedOff = ConversationParts.Of(thread, string.Empty, string.Empty, null, imageCheck: AttachedImageCheck.LeftOut(AttachedImageIssue.IMAGES_DISABLED), toolDefinitions: null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(described.Documents, Is.EqualTo(new[] { stored }));
            Assert.That(described.DraftDocuments, Is.EqualTo(new[] { stored }));
            Assert.That(withoutModel.Documents, Is.EqualTo(new[] { stored }));
            Assert.That(switchedOff.Documents, Is.Empty);
            Assert.That(described.Images + described.DraftImages, Is.Zero);
        }
    }

    [Test]
    public void AnImageNobodyDescribedYetIsNamedAndNotCounted()
    {
        var image = FileAttachment.FromPath(this.WriteFile("photo.png", "not really a png"));

        var described = ConversationParts.Of(null, string.Empty, "Look", [image], imageCheck: DESCRIBED, toolDefinitions: null);
        var sentThemselves = ConversationParts.Of(null, string.Empty, "Look", [image], imageCheck: SENT_THEMSELVES, toolDefinitions: null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(described.DraftImages, Is.EqualTo(1));
            Assert.That(described.ImagesAreDescribed, Is.True);
            Assert.That(sentThemselves.ImagesAreDescribed, Is.False);
        }
    }

    [Test]
    public void AnImageWithoutADescriptionStaysOutOfARunningRequest()
    {
        var path = this.WriteFile("photo.png", "not really a png");
        var block = Block("Look at this.");
        var text = (ContentText)block.Content!;
        text.FileAttachments.Add(FileAttachment.FromPath(path));
        text.RuntimePreparedImages = PreparedImages.Without(ImageDelivery.DESCRIBED, 1);

        var parts = ConversationParts.Of(new() { Blocks = [block] }, string.Empty, string.Empty, null, imageCheck: null, toolDefinitions: null);

        Assert.That(parts.Images, Is.Zero, "Describing it failed, and the request goes on without it.");
    }

    [Test]
    public void ABlockWithoutTextCountsWhileItsToolsAreStillRunning()
    {
        //
        // While a model calls tools there is no text yet: the answer arrives in one piece at the
        // end, and everything in between travels with every further round of the same request. The
        // block which looks emptiest is therefore the one whose request is growing the fastest --
        // and the one which used to be skipped for having nothing to say.
        //
        var running = Block(string.Empty);
        ((ContentText)running.Content!).PendingToolConversation = ["What the web search found.", "What the page said."];

        var parts = ConversationParts.Of(new() { Blocks = [running] }, string.Empty, string.Empty, null, imageCheck: SENT_THEMSELVES, toolDefinitions: null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parts.Texts, Is.Empty);
            Assert.That(parts.ToolConversation, Is.EqualTo(new[] { "What the web search found.", "What the page said." }));
            Assert.That(parts.GrowingTexts, Is.Empty, "The tool conversation is a part of its own, so that its share can be named.");
        }
    }

    [Test]
    public void TwoToolResultsWhichReadTheSameCostTwice()
    {
        //
        // The request carries both, so both are paid for. Folding them into one would promise a
        // smaller request than the one which is sent -- and a model reading the same page twice is
        // not a rare accident but a thing that happens on any busy search.
        //
        var running = Block(string.Empty);
        ((ContentText)running.Content!).PendingToolConversation = ["The same page.", "The same page."];

        var parts = ConversationParts.Of(new() { Blocks = [running] }, string.Empty, string.Empty, null, imageCheck: SENT_THEMSELVES, toolDefinitions: null);

        Assert.That(parts.ToolConversation, Is.EqualTo(new[] { "The same page.", "The same page." }));
    }

    [Test]
    public void OnceTheAnswerStandsTheToolConversationIsGone()
    {
        //
        // It travels with the rounds of one request and with nothing afterwards: the next request is
        // built from the messages alone. A number which kept counting it would report a window
        // fuller than it is, and would never fall back.
        //
        var answered = Block("Here is what I found.");
        var content = (ContentText)answered.Content!;
        content.PendingToolConversation = ["What the web search found."];
        content.EndToolRun();

        var parts = ConversationParts.Of(new() { Blocks = [answered] }, string.Empty, string.Empty, null, imageCheck: SENT_THEMSELVES, toolDefinitions: null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parts.Texts, Is.EqualTo(new[] { "Here is what I found." }));
            Assert.That(parts.ToolConversation, Is.Empty);
        }
    }

    [Test]
    public void TheToolSchemasCountAndTheyCountWithWhatStands()
    {
        //
        // Every request carries the schema of every offered tool, whether or not the model calls a
        // single one of them. They belong with the lasting texts: a schema is the same string all
        // session long, so its count is worth remembering.
        //
        var parts = ConversationParts.Of(null, string.Empty, string.Empty, null, imageCheck: SENT_THEMSELVES, toolDefinitions:
        [
            Tool("web_search", "Searches the web.", """{"type":"object"}"""),
            Tool("read_web_page", "Reads one page.", """{"type":"string"}"""),
        ]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parts.Texts, Is.EqualTo(new[]
            {
                """web_searchSearches the web.{"type":"object"}""",
                """read_web_pageReads one page.{"type":"string"}""",
            }));

            Assert.That(parts.GrowingTexts, Is.Empty);
        }
    }

    [Test]
    public void AToolWhichStatesNoArgumentsCountsLikeAnyOther()
    {
        //
        // A definition which never names a parameter schema leaves an empty JSON element behind,
        // and asking such an element for its text throws. A tool arriving from a plugin may well
        // say nothing about its arguments, and the number under the input field is not the place
        // to find that out.
        //
        var parts = ConversationParts.Of(null, string.Empty, string.Empty, null, imageCheck: SENT_THEMSELVES, toolDefinitions:
        [
            new() { Function = new() { Name = "ping", DescriptionForLLM = "Says hello." } },
        ]);

        Assert.That(parts.Texts, Is.EqualTo(new[] { "pingSays hello." }));
    }

    private static ToolDefinition Tool(string name, string description, string parameterSchema) => new()
    {
        Function = new()
        {
            Name = name,
            DescriptionForLLM = description,
            Parameters = JsonDocument.Parse(parameterSchema).RootElement.Clone(),
        },
    };

    private static ContentBlock Block(string text) => new()
    {
        ContentType = ContentType.TEXT,
        Role = ChatRole.USER,
        Content = new ContentText { Text = text },
    };

    private string WriteFile(string name, string content)
    {
        var path = Path.Combine(this.directory, name);
        File.WriteAllText(path, content);
        return path;
    }
}
