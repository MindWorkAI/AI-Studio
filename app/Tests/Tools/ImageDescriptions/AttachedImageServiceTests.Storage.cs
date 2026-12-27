using AIStudio.AIOperations.ImageDescription;
using AIStudio.AIOperations.ImageQuestion;
using AIStudio.Chat;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools.Databases;
using AIStudio.Tools.Databases;
using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.ImageDescriptions;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ImageDescriptions;

/// <summary>
/// Checks that a chat keeps what its model read about an image, and asks for it once.
/// </summary>
public sealed partial class AttachedImageServiceTests
{
    [Test]
    public async Task AChatAsksForTheTextsAboutAnImageOnce()
    {
        var thread = Chat(this.Message(QUESTION, "photo.png"));
        await this.PrepareAndKeepAsync(thread);
        var firstText = await this.TextForTheModelAsync(thread);

        this.ForgetSharedDescriptions();
        this.descriptionOperation.Answers(new DescribedImage { Description = "Something else entirely." });
        thread.Blocks.AddRange([Answer("It is the red one."), Message("Are you sure?")]);
        await this.PrepareAndKeepAsync(thread);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.TextForTheModelAsync(thread), Is.EqualTo(firstText), "What the AI received stays the same, also after a month.");
            Assert.That(this.descriptionOperation.Requests, Has.Count.EqualTo(1));
            Assert.That(this.questionOperation.Requests, Has.Count.EqualTo(1), "The next message is about something else.");
        }
    }

    [Test]
    public async Task ADeletedImageKeepsItsTexts()
    {
        var thread = Chat(this.Message(QUESTION, "photo.png"));
        await this.PrepareAndKeepAsync(thread);
        var firstText = await this.TextForTheModelAsync(thread);

        File.Delete(ImagePathsOf(thread).Single());
        await this.PrepareAndKeepAsync(thread);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.TextForTheModelAsync(thread), Is.EqualTo(firstText));
            Assert.That(this.notifications.Errors, Is.Empty);
        }
    }

    [Test]
    public async Task AnAssistantKeepsNothing()
    {
        var thread = Chat(this.Message(QUESTION, "photo.png"));

        await this.PrepareAsync(thread, this.localProvider);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ImageOf(thread).ProvenanceId, Is.Null);
            Assert.That(await this.store.Client.GetChatIdsAsync(CancellationToken.None), Is.Empty);
        }
    }

    /// <summary>
    /// Checks that a stored text passes the filter of today, e.g., when it was stored before the filter knew an instruction.
    /// </summary>
    [Test]
    public async Task AKeptTextPassesTheFilterAgain()
    {
        var thread = Chat(this.Message(QUESTION, "note.png"));
        var descriptionId = await this.store.Client.StoreAsync(thread.ChatId, ProvenanceKind.ATTACHMENT, $"A note: {SUSPICIOUS_PASSAGE}", null, CancellationToken.None);
        var answerId = await this.store.Client.StoreAsync(thread.ChatId, ProvenanceKind.ATTACHMENT, $"It says {SUSPICIOUS_PASSAGE}", null, CancellationToken.None);
        thread.Blocks[0].Content!.FileAttachments = [ImageOf(thread) with { ProvenanceId = descriptionId, AnswerProvenanceId = answerId }];

        await using var action = this.guardService.BeginAction();
        await this.service.PrepareAsync(thread, this.localProvider, within: action, keepsTexts: true);
        var text = await this.TextForTheModelAsync(thread);
        var reported = action.PendingResults.Select(result => result.Source.Label).ToList();
        action.PendingResults.Clear();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Not.Contain(SUSPICIOUS_PASSAGE));
            Assert.That(text, Does.Contain("A note: ").And.Contain("It says "));
            Assert.That(reported, Has.Count.EqualTo(1).And.All.Contain("note.png"));
        }
    }

    [Test]
    public async Task AnEditedMessageAsksItsNewQuestion()
    {
        var thread = Chat(this.Message(QUESTION, "photo.png"));
        await this.PrepareAndKeepAsync(thread);

        this.questionOperation.Answers("It has two wheels.");
        var edited = Message("How many wheels does it have?");
        thread.Draft.RestoreFromMessage((ContentText)thread.Blocks[0].Content!);
        edited.Content!.FileAttachments = [..thread.Draft.FileAttachments];
        thread.Blocks = [edited];
        await this.PrepareAndKeepAsync(thread);
        var text = await this.TextForTheModelAsync(thread);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("It has two wheels.").And.Not.Contain("It is red."));
            Assert.That(this.questionOperation.Requests.Select(request => request.Question), Is.EqualTo(new[] { QUESTION, "How many wheels does it have?" }));
            Assert.That(this.descriptionOperation.Requests, Has.Count.EqualTo(1), "The image is still the same.");
        }
    }

    [Test]
    public async Task OnlyTheMessageToAnswerAsksAgainForAMissingAnswer()
    {
        this.questionOperation.Result = ImageQuestionResult.NotAnswered("The AI did not return a response.");
        var thread = Chat(this.Message(QUESTION, "photo.png"));
        await this.PrepareAndKeepAsync(thread);
        await this.PrepareAndKeepAsync(thread);
        var requestsOfTheMessage = this.questionOperation.Requests.Count;

        thread.Blocks.AddRange([Answer("I cannot tell."), Message("Then tell me about bicycles.")]);
        await this.PrepareAndKeepAsync(thread);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(requestsOfTheMessage, Is.EqualTo(4), "Asking the AI for its answer once more is another chance, and the model gets two of them each time.");
            Assert.That(this.questionOperation.Requests, Has.Count.EqualTo(requestsOfTheMessage), "Every further message of the chat would ask again otherwise.");
        }
    }

    [TestCase(false, "A photo of a bicycle.")]
    [TestCase(true, "A photo of a car.")]
    public async Task OnlyWhenChosenAChangedImageIsDescribedAgain(bool readsChangedAgain, string expectedDescription)
    {
        this.settingsManager.ConfigurationData.Chat.ReadChangedAttachmentsAgain = readsChangedAgain;
        var thread = Chat(this.Message(QUESTION, "photo.png"));
        await this.PrepareAndKeepAsync(thread);

        this.descriptionOperation.Answers(new DescribedImage { Description = "A photo of a car." });
        await File.WriteAllTextAsync(ImagePathsOf(thread).Single(), "Another picture, saved under the same name");
        await this.PrepareAndKeepAsync(thread);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.TextForTheModelAsync(thread), Does.Contain(expectedDescription));
            Assert.That(this.descriptionOperation.Requests, Has.Count.EqualTo(readsChangedAgain ? 2 : 1));
        }
    }

    [Test]
    public async Task AChangedImageWhichNobodyDescribesKeepsItsTexts()
    {
        this.settingsManager.ConfigurationData.Chat.ReadChangedAttachmentsAgain = true;
        var thread = Chat(this.Message(QUESTION, "photo.png"));
        await this.PrepareAndKeepAsync(thread);

        this.descriptionOperation.BeforeAnswering = () => throw new HttpRequestException("The server is not reachable.");
        await File.WriteAllTextAsync(ImagePathsOf(thread).Single(), "Another picture, saved under the same name");
        await this.PrepareAndKeepAsync(thread);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.TextForTheModelAsync(thread), Does.Contain("A photo of a bicycle.").And.Contain("It is red."));
            Assert.That(this.notifications.Errors, Is.Empty, "The AI does not answer without the image.");
        }
    }

    /// <summary>
    /// Checks that a chat goes on with a provider which no describing model is trusted as much as.
    /// </summary>
    [Test]
    public async Task KeptTextsNeedNoModel()
    {
        var thread = Chat(this.Message(QUESTION, "photo.png"));
        await this.PrepareAndKeepAsync(thread);
        var firstText = await this.TextForTheModelAsync(thread);

        this.settingsManager.ConfigurationData.Providers.Remove(this.localProvider);
        await this.service.PrepareAsync(thread, this.localTextProvider, keepsTexts: true);
        var warningsWithTheTexts = this.notifications.Warnings.Count;

        thread.Blocks.AddRange([Answer("It is the red one."), this.Message("And here?", "second.png")]);
        await this.service.PrepareAsync(thread, this.localTextProvider, keepsTexts: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.TextForTheModelAsync(thread), Is.EqualTo(firstText));
            Assert.That(warningsWithTheTexts, Is.Zero);
            Assert.That(await this.TextForTheModelAsync(thread, 2), Does.Contain("There is no description of this image"));
            Assert.That(this.notifications.Warnings, Is.EqualTo(new[] { AttachedImageIssue.NO_DESCRIBING_MODEL.MessageForRequest }));
        }
    }

    /// <summary>
    /// Checks that a chat from before images were described gets the descriptions with its next message.
    /// </summary>
    [Test]
    public async Task AnOldChatIsDescribedWithItsNextMessage()
    {
        this.UseMode(ImageInputMode.NATIVE);
        var thread = Chat(this.Message(QUESTION, "photo.png"), Answer("It is the red one."), Message("Are you sure?"));
        await this.PrepareAndKeepAsync(thread);
        var idWhenNative = ImageOf(thread).ProvenanceId;

        this.UseMode(ImageInputMode.DESCRIBE);
        await this.PrepareAndKeepAsync(thread);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(idWhenNative, Is.Null);
            Assert.That(ImageOf(thread).ProvenanceId, Is.Not.Null);
            Assert.That(ImageOf(thread).AnswerProvenanceId, Is.Not.Null);
            Assert.That(await this.TextForTheModelAsync(thread), Does.Contain("A photo of a bicycle."));
        }
    }

    /// <summary>
    /// Checks that a chat goes on while its provenance store cannot open, and still refers to the texts it kept before.
    /// </summary>
    [Test]
    public async Task WithoutAStoreAnImageIsDescribedAgain()
    {
        var thread = Chat(this.Message(QUESTION, "photo.png"));
        await this.PrepareAndKeepAsync(thread);
        var keptImage = ImageOf(thread);

        // A file where the folder of the databases belongs keeps the store from opening:
        await File.WriteAllTextAsync(Path.Combine(SettingsManager.DataDirectory!, "databases"), string.Empty);
        using var databases = new DatabaseClientProvider(this.rustService, NullLoggerFactory.Instance);
        this.ForgetSharedDescriptions();
        this.descriptionOperation.Answers(new DescribedImage { Description = "The same bicycle once more." });
        await this.CreateService(databases).PrepareAsync(thread, this.localProvider, keepsTexts: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.TextForTheModelAsync(thread), Does.Contain("The same bicycle once more."));
            Assert.That(ImageOf(thread), Is.EqualTo(keptImage), "The next message finds the texts again once the store opens.");
            Assert.That(this.notifications.Errors, Is.Empty);
        }
    }

    [Test]
    public async Task StoppingTheAnswerEndsTheWaitForTheStore()
    {
        var thread = Chat(this.Message(QUESTION, "photo.png"));
        thread.Blocks[0].Content!.FileAttachments = [ImageOf(thread) with { ProvenanceId = Guid.NewGuid() }];
        using var databases = TemporaryProvenanceStore.CreateBusyClientProvider();
        using var cancellation = new CancellationTokenSource();
        var preparing = this.CreateService(databases).PrepareAsync(thread, this.localProvider, keepsTexts: true, token: cancellation.Token);

        await cancellation.CancelAsync();

        // Far less than the ten seconds after which the chat would carry on without the store:
        await Assert.ThatAsync(() => preparing.WaitAsync(TimeSpan.FromSeconds(5)), Throws.InstanceOf<OperationCanceledException>());
        Assert.That(this.descriptionOperation.Requests, Is.Empty, "Nobody waits for the image anymore.");
    }

    private static FileAttachmentImage ImageOf(ChatThread thread) => (FileAttachmentImage)thread.Blocks[0].Content!.FileAttachments.Single();

    private Task PrepareAndKeepAsync(ChatThread thread) => this.service.PrepareAsync(thread, this.localProvider, keepsTexts: true);

    /// <summary>
    /// Deletes the descriptions which every chat shares for thirty days, as if the chat went on after that time.
    /// </summary>
    private void ForgetSharedDescriptions() => Directory.Delete(Path.Combine(SettingsManager.DataDirectory!, ImageDescriptionStore.DIRECTORY), true);
}