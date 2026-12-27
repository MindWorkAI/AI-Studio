using AIStudio.AIOperations;
using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases;
using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Security;

namespace AIStudio.Tools.ImageDescriptions;

/// <summary>
/// Decides what the model of a chat or an assistant gets of the images attached to its messages.
/// </summary>
/// <remarks>
/// The filter against prompt injections reads texts only, so an image could carry an instruction to the model which nobody
/// sees. By default, the model therefore gets a filtered text about each image, see ImageDescriptionService, and never the
/// image. The user or the organization may leave images out altogether, or send them as they are, see ImageInputMode.
/// <br/><br/>
///
/// Every request with attached images goes through PrepareAsync first, which notes the decision on the messages. Building
/// the messages adds an image only when it finds ImageDelivery.NATIVE there. So a place which forgets to prepare a request
/// sends no image, rather than an unfiltered one.<br/><br/>
///
/// A chat keeps the texts about its images like those of its documents, see FileAttachment.ProvenanceId. So the model reads
/// the same about an image in every request, also when the file is gone by now, and nobody describes it twice.<br/><br/>
///
/// What the texts leave out, the model asks for later through Ask About Attached Image, see AskAsync.
/// </remarks>
public sealed class AttachedImageService(SettingsManager settingsManager, ImageDescriptionService imageDescriptionService, DatabaseClientProvider databaseClientProvider, PromptInjectionGuardService guardService, MessageBus messageBus, ILogger<AttachedImageService> logger)
{
    /// <summary>
    /// What describing the images of one request shares.
    /// </summary>
    /// <param name="Thread">The chat.</param>
    /// <param name="Answer">The answer which waits for the images, and names the model which describes them; null when nobody sees it, or may learn that name.</param>
    /// <param name="ChatProviderId">The ID of the provider of the chat.</param>
    /// <param name="Describer">The provider whose model describes the images; null when none may.</param>
    /// <param name="Restrictions">What a model has to meet which describes the images.</param>
    /// <param name="KeepsTexts">Whether the chat keeps the texts about its images.</param>
    /// <param name="StoredTexts">The filtered texts the chat kept before, by the IDs of their entries.</param>
    /// <param name="ReportingScope">The action which reports what the filter removed.</param>
    /// <param name="Slots">Lets only a few images be described at the same time.</param>
    /// <param name="HidesModelIdentity">Whether messages to the user leave out which model describes the images.</param>
    private sealed record DescribingRun(ChatThread Thread, ContentText? Answer, string ChatProviderId, AIStudio.Settings.Provider? Describer, ChatRestrictions Restrictions, bool KeepsTexts, IReadOnlyDictionary<Guid, string> StoredTexts, PromptInjectionReportingScope ReportingScope, SemaphoreSlim Slots, bool HidesModelIdentity);

    /// <summary>
    /// An attached image together with what the model gets about it.
    /// </summary>
    /// <param name="Attachment">The attachment, with the entries of its texts once the chat kept them.</param>
    /// <param name="Text">The filtered text; null when the image stays out of the request.</param>
    private sealed record PreparedImage(FileAttachment Attachment, AttachedImageText? Text);

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(AttachedImageService).Namespace, nameof(AttachedImageService));

    /// <summary>
    /// How many images of a request are described at the same time: enough to save the user time, few enough for the rate
    /// limits of a provider and for a server which runs its model on its own.
    /// </summary>
    private const int MAX_IMAGES_AT_ONCE = 3;

    /// <summary>
    /// How long a message of a chat may be to go along as the question about its images. A longer one holds more than a
    /// question, e.g., a pasted document, and the describing model would read all of it once per image.
    /// </summary>
    internal const int MAX_QUESTION_CHARACTERS = 4_000;

    /// <summary>
    /// How long the question of an assistant may be. It names on purpose what its task needs, e.g., the rules of a policy,
    /// so it gets more room than a message of a chat.
    /// </summary>
    internal const int MAX_ASSISTANT_QUESTION_CHARACTERS = 20_000;

    /// <summary>
    /// Whether the app settings let a model describe the attached images, rather than sending or dropping them.
    /// </summary>
    public bool DescribesImages => settingsManager.ConfigurationData.App.ImageInputMode is ImageInputMode.DESCRIBE;

    /// <summary>
    /// The images attached to a chat, each with the number under which its message names it to the model.
    /// </summary>
    /// <remarks>
    /// The only place which counts them: the messages and the tool which asks about an image must mean the same one. The
    /// numbers count on through the whole chat, so a new message leaves those of the earlier ones as they are.
    /// </remarks>
    /// <param name="thread">The chat.</param>
    /// <returns>The images in the order of the messages.</returns>
    public static IReadOnlyList<NumberedImage> ImagesOf(ChatThread thread) =>
        [..MessagesWithImagesOf(thread).SelectMany(block => TextOf(block).AttachedImages).Select((image, index) => new NumberedImage(index + 1, image))];

    /// <summary>
    /// The messages which send images: without a text, a message is left out of a request as a whole.
    /// </summary>
    private static List<ContentBlock> MessagesWithImagesOf(ChatThread thread) =>
        thread.Blocks.Where(block => block is { ContentType: ContentType.TEXT, Content: ContentText { IsStreaming: false } text } && !string.IsNullOrWhiteSpace(text.Text) && text.FileAttachments.ContainsImages()).ToList();

    /// <summary>
    /// Whether the model of a chat may ask another one about the attached images.
    /// </summary>
    /// <remarks>
    /// Only where it knows them from their descriptions, and as long as the file of at least one image is there: a model has
    /// to look at the image again for an answer.
    /// </remarks>
    /// <param name="provider">The provider of the chat.</param>
    /// <param name="thread">The chat.</param>
    /// <param name="component">The component the chat runs in.</param>
    /// <param name="draftAttachments">What is attached to the message being written, which the chat does not hold yet; null for nothing.</param>
    /// <returns>True when there is an image to ask about and a model which may look at it.</returns>
    public bool AnswersQuestions(AIStudio.Settings.Provider provider, ChatThread thread, Components component, IEnumerable<FileAttachment>? draftAttachments = null)
    {
        if (!this.DescribesImages || !ImagesOf(thread).Select(image => image.Attachment).Concat(draftAttachments ?? []).Any(attachment => attachment is { IsImage: true, Exists: true }))
            return false;

        return this.Check(provider, thread.CaptureRestrictions(), component).Delivery is ImageDelivery.DESCRIBED;
    }

    /// <summary>
    /// Tells in advance which provider would look at an attached image to answer a question about it.
    /// </summary>
    /// <param name="chatProviderId">The ID of the provider of the chat.</param>
    /// <param name="chatProviderConfidence">How much that provider is trusted.</param>
    /// <param name="thread">The chat.</param>
    /// <returns>The choice, with the reasons why the others were not chosen.</returns>
    public AIOperationProviderChoice PreviewProvider(string chatProviderId, ConfidenceLevel chatProviderConfidence, ChatThread thread) =>
        imageDescriptionService.PreviewProvider(chatProviderId, this.RestrictionsForDescribing(chatProviderConfidence, thread.CaptureRestrictions(), thread.RuntimeComponent));

    /// <summary>
    /// Asks a model about an attached image, for the model of the chat.
    /// </summary>
    /// <remarks>
    /// The model has to meet the same as the one which described the image for the chat. Usually, it is the same one: then
    /// the description is stored, and it writes only the answer.
    /// </remarks>
    /// <param name="image">The image.</param>
    /// <param name="question">What the model of the chat wants to know.</param>
    /// <param name="chatProviderId">The ID of the provider of the chat.</param>
    /// <param name="chatProviderConfidence">How much that provider is trusted.</param>
    /// <param name="thread">The chat.</param>
    /// <param name="reportingScope">The action which reports what the filter removed.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The filtered description and answer, and what is missing of them.</returns>
    public Task<ImageDescriptionOutcome> AskAsync(FileAttachment image, string question, string chatProviderId, ConfidenceLevel chatProviderConfidence, ChatThread thread, PromptInjectionReportingScope reportingScope, CancellationToken token = default) =>
        imageDescriptionService.DescribeAsync(image.FilePath, question, chatProviderId, this.RestrictionsForDescribing(chatProviderConfidence, thread.CaptureRestrictions(), thread.RuntimeComponent), reportingScope, token);

    /// <summary>
    /// Lets a model describe one image, for a run which gives each of its files a request of its own.
    /// </summary>
    /// <remarks>
    /// Tells the user nothing, unlike PrepareAsync: in such a run, a file whose image nobody could describe fails with its
    /// reason, instead of an answer without the image which looks like a result. The caller asks Check first, notes the text
    /// on the message, see PreparedImages.Described, and sets ChatThread.RuntimeImagesArePrepared.
    /// </remarks>
    /// <param name="imagePath">The full path of the image.</param>
    /// <param name="question">What the assistant wants to know about the image; empty for nothing in particular.</param>
    /// <param name="provider">The provider which gets the text about the image.</param>
    /// <param name="restrictions">What the assistant demands of a provider which sees its content.</param>
    /// <param name="component">The assistant.</param>
    /// <param name="reportingScope">The action which reports what the filter removed.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The filtered description and answer, and what is missing of them.</returns>
    public Task<ImageDescriptionOutcome> DescribeSingleAsync(string imagePath, string question, AIStudio.Settings.Provider provider, ChatRestrictions restrictions, Components component, PromptInjectionReportingScope reportingScope, CancellationToken token = default) =>
        imageDescriptionService.DescribeAsync(imagePath, AssistantQuestionOf(question), provider.Id, this.RestrictionsForDescribing(provider.GetConfidenceLevel(settingsManager), restrictions, component), reportingScope, token);

    /// <summary>
    /// Tells in advance what happens to images attached to a chat.
    /// </summary>
    /// <param name="provider">The provider of the chat.</param>
    /// <param name="restrictions">What the chat demands of a provider which sees its content.</param>
    /// <param name="component">The component the chat runs in.</param>
    /// <returns>What happens to the images, and why the AI gets none of them.</returns>
    public AttachedImageCheck Check(AIStudio.Settings.Provider provider, ChatRestrictions restrictions, Components component)
    {
        switch (settingsManager.ConfigurationData.App.ImageInputMode)
        {
            case ImageInputMode.DISABLED:
                return AttachedImageCheck.LeftOut(AttachedImageIssue.IMAGES_DISABLED);

            case ImageInputMode.NATIVE:
                return provider.SupportsImageInput()
                    ? new(ImageDelivery.NATIVE, AttachedImageIssue.NONE, AIStudio.Settings.Provider.NONE)
                    : AttachedImageCheck.LeftOut(AttachedImageIssue.MODEL_READS_NO_IMAGES);

            default:
                var choice = imageDescriptionService.PreviewProvider(provider.Id, this.RestrictionsForDescribing(provider.GetConfidenceLevel(settingsManager), restrictions, component));
                return choice.HasProvider
                    ? new(ImageDelivery.DESCRIBED, AttachedImageIssue.NONE, choice.Provider)
                    : AttachedImageCheck.LeftOut(AttachedImageIssue.NO_DESCRIBING_MODEL);
        }
    }

    /// <summary>
    /// Decides what a request does with the images attached to its messages, and gets their descriptions.
    /// </summary>
    /// <remarks>
    /// Has to run before every request, after everything which may tighten the restrictions of the chat. It notes the
    /// result on the messages, see ContentText.RuntimePreparedImages. An image which cannot be described stays out of the
    /// request; it never goes along unfiltered instead. The user learns about it, and so does the model.
    /// </remarks>
    /// <param name="thread">The chat which the request sends.</param>
    /// <param name="provider">The provider which answers.</param>
    /// <param name="answer">The answer the request is for, which names the describing model while it works and lists what the filter removed; null when nobody sees it.</param>
    /// <param name="within">The action the request belongs to, which reports what the filter removed; null when it is one of its own.</param>
    /// <param name="keepsTexts">Whether the chat keeps the texts about its images, like those of its documents. An assistant makes its messages anew with every run, so it keeps none, see ChatThread.StoreAttachedDocumentsAsync.</param>
    /// <param name="hidesModelIdentity">Whether nobody may learn which model answers, see IProvider.HidesIdentity. Often, the same model describes the images, so nothing names that one either.</param>
    /// <param name="token">The cancellation token.</param>
    public async Task PrepareAsync(ChatThread thread, AIStudio.Settings.Provider provider, ContentText? answer = null, PromptInjectionReportingScope? within = null, bool keepsTexts = false, bool hidesModelIdentity = false, CancellationToken token = default)
    {
        var blocks = MessagesWithImagesOf(thread);
        if (blocks.Count is 0)
            return;

        // Until everything is decided, no image leaves AI Studio, whatever an earlier request decided:
        foreach (var block in blocks)
            TextOf(block).RuntimePreparedImages = PreparedImages.NOT_PREPARED;

        var restrictions = thread.CaptureRestrictions();
        var check = thread.RuntimeImagesAreNative
            ? new AttachedImageCheck(ImageDelivery.NATIVE, AttachedImageIssue.NONE, AIStudio.Settings.Provider.NONE)
            : this.Check(provider, restrictions, thread.RuntimeComponent);

        // Texts which the chat kept need no model anymore, e.g., after the user chose a provider which no other one is trusted as much as:
        var describer = check.Delivery is ImageDelivery.DESCRIBED ? check.DescribingProvider : null;
        if (describer is not null || check.KeptTextsReachTheAI && blocks.SelectMany(block => TextOf(block).AttachedImages).Any(image => image.ProvenanceId is not null))
        {
            await using var reportingScope = guardService.BeginAction(within, recordInto: answer);
            using var slots = new SemaphoreSlim(MAX_IMAGES_AT_ONCE);
            var storedTexts = await this.ReadStoredTextsAsync(blocks, reportingScope, token);
            var run = new DescribingRun(thread, hidesModelIdentity ? null : answer, provider.Id, describer, this.RestrictionsForDescribing(provider.GetConfidenceLevel(settingsManager), restrictions, thread.RuntimeComponent), keepsTexts, storedTexts, reportingScope, slots, hidesModelIdentity);
            try
            {
                await this.DescribeAsync(blocks, run, token);
            }
            finally
            {
                await ShowDescriberAsync(run.Answer, null);
            }

            return;
        }

        var number = 1;
        foreach (var text in blocks.Select(TextOf))
        {
            text.RuntimePreparedImages = PreparedImages.Without(check.Delivery, number);
            number += text.AttachedImages.Count;
        }

        if (check.ReachesTheAI)
            return;

        logger.LogWarning("The images attached to {MessageCount} messages do not reach the model. Reason={Issue}", blocks.Count, check.Issue);

        //
        // Who switched images off knows that the AI gets none of the earlier ones. A new one deserves the message, and so does
        // everything else which keeps the images away, e.g., another provider in the middle of a chat:
        //
        var isAboutThisQuestion = ReferenceEquals(blocks[^1], thread.Blocks.LastOrDefault(block => block.Role is ChatRole.USER));
        if (check.Issue is not AttachedImageIssue.IMAGES_DISABLED || isAboutThisQuestion)
            await messageBus.SendWarning(new(AppIcons.IMAGE_NOT_SUPPORTED, check.Issue.MessageForRequest));
    }

    /// <summary>
    /// Whether the chat kept a text about at least one image of the given messages which may still reach an AI.
    /// </summary>
    /// <remarks>
    /// Whoever switched images off wants no AI to learn what they show, the kept texts included.
    /// </remarks>
    /// <param name="messages">The messages of the chat.</param>
    public bool HasKeptTexts(IEnumerable<ContentBlock> messages) =>
        settingsManager.ConfigurationData.App.ImageInputMode is not ImageInputMode.DISABLED && messages.Any(block => block.Content is ContentText text && text.AttachedImages.Any(image => image.ProvenanceId is not null));

    /// <summary>
    /// Reads what the chat kept about the images of some of its messages, for a request which reads the messages without looking at an image.
    /// </summary>
    /// <remarks>
    /// Nobody describes an image for it, so a chat full of images costs no further request.
    /// </remarks>
    /// <param name="thread">The chat, which decides about the numbers of the images.</param>
    /// <param name="messages">The messages to read.</param>
    /// <param name="within">The action the request belongs to, which reports what the filter removed; null when it is one of its own.</param>
    /// <returns>The filtered texts by their messages. A message is missing when the chat kept no text about any of its images.</returns>
    public async Task<IReadOnlyDictionary<ContentBlock, PreparedImages>> ReadKeptTextsAsync(ChatThread thread, IReadOnlyCollection<ContentBlock> messages, PromptInjectionReportingScope? within = null)
    {
        var keptTexts = new Dictionary<ContentBlock, PreparedImages>(ReferenceEqualityComparer.Instance);
        if (!this.HasKeptTexts(messages))
            return keptTexts;

        await using var reportingScope = guardService.BeginAction(within);
        var asked = messages.ToHashSet<ContentBlock>(ReferenceEqualityComparer.Instance);
        var blocks = MessagesWithImagesOf(thread);
        var storedTexts = await this.ReadStoredTextsAsync(blocks.Where(asked.Contains).ToList(), reportingScope, CancellationToken.None);
        var number = 1;
        foreach (var block in blocks)
        {
            var images = TextOf(block).AttachedImages;
            var texts = new Dictionary<string, AttachedImageText>(StringComparer.Ordinal);
            foreach (var image in images)
                if (KeptTextOf(image, storedTexts) is { } kept)
                    texts[image.FilePath] = kept;

            if (texts.Count > 0)
                keptTexts[block] = new PreparedImages(ImageDelivery.DESCRIBED, number, texts);

            number += images.Count;
        }

        return keptTexts;
    }

    private static ContentText TextOf(ContentBlock block) => (ContentText)block.Content!;

    /// <summary>
    /// Lets the waiting answer name the model which describes the images, or no longer.
    /// </summary>
    /// <param name="answer">The answer; null when nobody sees it.</param>
    /// <param name="describer">The provider of the model, or null once it is done.</param>
    private static async Task ShowDescriberAsync(ContentText? answer, AIStudio.Settings.Provider? describer)
    {
        if (answer is null || answer.RuntimeImageDescriber == describer)
            return;

        answer.RuntimeImageDescriber = describer;
        await answer.StreamingEvent();
    }

    /// <summary>
    /// What a model has to meet which describes the attached images of a chat.
    /// </summary>
    /// <remarks>
    /// The user chose the provider of the chat for its content, and the images belong to it. A model of a less trusted
    /// provider must not see them just because the one of the chat reads no images. That counts for the model of the AI
    /// task as well.
    /// </remarks>
    /// <param name="chatProviderConfidence">How much the provider of the chat is trusted.</param>
    /// <param name="restrictions">What the chat demands of a provider which sees its content.</param>
    /// <param name="component">The component the chat runs in.</param>
    private ChatRestrictions RestrictionsForDescribing(ConfidenceLevel chatProviderConfidence, ChatRestrictions restrictions, Components component) => restrictions
        .StricterOf(ChatRestrictions.NONE with { ProviderConfidence = chatProviderConfidence })
        .StricterOf(ChatRestrictions.NONE with { ProviderConfidence = settingsManager.GetMinimumConfidenceLevel(component) });

    /// <summary>
    /// Reads the texts which the chat kept about its images, and filters them once more.
    /// </summary>
    /// <remarks>
    /// They were filtered before they were stored. Filtering them again applies the rules of today, as for the stored texts
    /// of documents.
    /// </remarks>
    /// <param name="blocks">The messages with images.</param>
    /// <param name="reportingScope">The action which reports what the filter removed.</param>
    /// <param name="token">Ends the wait for the store and the reading when nobody needs the texts anymore; only then, this throws.</param>
    /// <returns>The filtered texts by the IDs of their entries. An entry which the store lacks, or cannot read, is missing, and without a store, all are.</returns>
    private async Task<IReadOnlyDictionary<Guid, string>> ReadStoredTextsAsync(IReadOnlyList<ContentBlock> blocks, PromptInjectionReportingScope reportingScope, CancellationToken token)
    {
        var filePaths = new Dictionary<Guid, string>();
        foreach (var image in blocks.SelectMany(block => TextOf(block).AttachedImages))
            foreach (var id in new[] { image.ProvenanceId, AnswerIdOf(image) }.OfType<Guid>())
                filePaths[id] = image.FilePath;

        if (filePaths.Count is 0)
            return new Dictionary<Guid, string>();

        IReadOnlyDictionary<Guid, ProvenanceEntry> entries;
        try
        {
            // The answer waits for this, so never without a limit:
            if (await databaseClientProvider.TryGetProvenanceStoreAsync(token) is not { } store)
                return new Dictionary<Guid, string>();

            entries = await store.GetEntriesAsync(filePaths.Keys, token);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !token.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Failed to read the stored texts about the attached images. The images are described again instead.");
            return new Dictionary<Guid, string>();
        }

        var ids = entries.Keys.ToList();
        var filteredTexts = await guardService.SanitizeAsync(ids.Select(id => new PromptInjectionText(entries[id].Content, PromptInjectionSource.ChatAttachment(filePaths[id]))).ToList(), reportingScope);
        return ids.Zip(filteredTexts).ToDictionary(pair => pair.First, pair => pair.Second);
    }

    /// <summary>
    /// Gets the texts about all images and notes them on their messages.
    /// </summary>
    private async Task DescribeAsync(IReadOnlyList<ContentBlock> blocks, DescribingRun run, CancellationToken token)
    {
        var messageToAnswer = run.Thread.Blocks.LastOrDefault(block => block.Role is ChatRole.USER);
        var number = 1;
        var messages = new List<Task>(blocks.Count);
        foreach (var block in blocks)
        {
            var text = TextOf(block);
            messages.Add(this.PrepareImagesOfAsync(text, QuestionOf(run.Thread, block, text), ReferenceEquals(block, messageToAnswer), number, run, token));
            number += text.AttachedImages.Count;
        }

        await Task.WhenAll(messages);

        // Without a model, no image was tried, so nobody told the user yet:
        if (run.Describer is null && blocks.Select(TextOf).Any(text => !text.RuntimePreparedImages.ReachesTheAI(text.AttachedImages)))
            await messageBus.SendWarning(new(AppIcons.IMAGE_NOT_SUPPORTED, AttachedImageIssue.NO_DESCRIBING_MODEL.MessageForRequest));
    }

    /// <summary>
    /// Gets the texts about the images of one message.
    /// </summary>
    /// <param name="text">The content of the message.</param>
    /// <param name="question">What the describing model is asked about the images; empty for nothing in particular.</param>
    /// <param name="isToAnswer">Whether the request asks the AI to answer this very message.</param>
    /// <param name="firstNumber">The number of the first image of the message.</param>
    /// <param name="run">What all images of the request share.</param>
    /// <param name="token">The cancellation token.</param>
    private async Task PrepareImagesOfAsync(ContentText text, string question, bool isToAnswer, int firstNumber, DescribingRun run, CancellationToken token)
    {
        var images = text.AttachedImages.DistinctBy(image => image.FilePath, StringComparer.Ordinal).ToList();
        var prepared = await Task.WhenAll(images.Select(image => this.PrepareImageAsync(image, question, isToAnswer, run, token)));

        // As a whole rather than one by one, since the user interface may read the list meanwhile:
        if (images.Zip(prepared).Any(pair => !ReferenceEquals(pair.First, pair.Second.Attachment)))
        {
            var attachments = prepared.ToDictionary(image => image.Attachment.FilePath, image => image.Attachment, StringComparer.Ordinal);
            text.FileAttachments = text.FileAttachments.Select(attachment => attachment.IsImage ? attachments.GetValueOrDefault(attachment.FilePath, attachment) : attachment).ToList();
        }

        text.RuntimePreparedImages = new PreparedImages(ImageDelivery.DESCRIBED, firstNumber, prepared
            .Where(image => image.Text is not null)
            .ToDictionary(image => image.Attachment.FilePath, image => image.Text!, StringComparer.Ordinal));
    }

    /// <summary>
    /// Takes the texts which the chat kept about an image, or gets new ones and keeps them.
    /// </summary>
    /// <remarks>
    /// The description stays the same for the whole chat, unless its file changed and the user chose to read changed files
    /// again, see DataChat.ReadChangedAttachmentsAgain. An answer is missing next to a description when the user edited the
    /// message, or when nobody could answer. Only the message which the AI answers now asks for it then: an earlier one
    /// would otherwise ask again with every further message of the chat.
    /// </remarks>
    private async Task<PreparedImage> PrepareImageAsync(FileAttachment image, string question, bool isToAnswer, DescribingRun run, CancellationToken token)
    {
        var kept = KeptTextOf(image, run.StoredTexts);
        var isChanged = kept is not null && run.KeepsTexts && settingsManager.ConfigurationData.Chat.ReadChangedAttachmentsAgain && image.ChangedSinceStored();
        var isAnswerMissing = kept is { Answer.Length: 0 } && question.Length > 0 && isToAnswer && File.Exists(image.FilePath);
        if (run.Describer is null || kept is not null && !isChanged && !isAnswerMissing)
            return new(image, kept);

        await ShowDescriberAsync(run.Answer, run.Describer);

        // Taken before anybody looks at the image, so that a change meanwhile counts as a change:
        var version = FileVersion.Of(image.FilePath);
        if (await this.DescribeImageAsync(image.FilePath, question, kept is null, run, token) is not { } described)
            return new(image, kept);

        if (kept is not null && !isChanged)
        {
            var answered = kept with { Answer = described.Answer };
            return new(run.KeepsTexts ? await this.KeepAsync(image, null, described.Answer, version, run.Thread.ChatId) : image, answered);
        }

        return new(run.KeepsTexts ? await this.KeepAsync(image, described.Description, described.Answer, version, run.Thread.ChatId) : image, described);
    }

    private static AttachedImageText? KeptTextOf(FileAttachment image, IReadOnlyDictionary<Guid, string> storedTexts)
    {
        if (image.ProvenanceId is not { } descriptionId || !storedTexts.TryGetValue(descriptionId, out var description))
            return null;

        return new(description, AnswerIdOf(image) is { } answerId ? storedTexts.GetValueOrDefault(answerId, string.Empty) : string.Empty);
    }

    private static Guid? AnswerIdOf(FileAttachment image) => (image as FileAttachmentImage)?.AnswerProvenanceId;

    /// <summary>
    /// Keeps the texts about an image with its chat.
    /// </summary>
    /// <param name="image">The image.</param>
    /// <param name="description">The filtered description; null when the chat keeps the one it has.</param>
    /// <param name="answer">The filtered answer; empty for none.</param>
    /// <param name="version">The state of the file before the image was described.</param>
    /// <param name="chatId">The chat.</param>
    /// <returns>The attachment with the entries of its texts. Whatever could not be stored is missing, and the next request gets it anew.</returns>
    private async Task<FileAttachment> KeepAsync(FileAttachment image, string? description, string answer, FileVersion? version, Guid chatId)
    {
        // Only an image attachment has a place for the answer:
        if ((image as FileAttachmentImage ?? image.Normalize()) is not FileAttachmentImage attachment)
            return image;

        try
        {
            // Not cancellable: what the model wrote is what the request sends. The answer waits for this, though, so never without a limit:
            if (await databaseClientProvider.TryGetProvenanceStoreAsync(CancellationToken.None) is not { } store)
                return image;

            if (description is not null)
            {
                if (await store.StoreAsync(chatId, ProvenanceKind.ATTACHMENT, description, null, CancellationToken.None) is not { } descriptionId)
                    return image;

                attachment = attachment with { ProvenanceId = descriptionId, Version = version, AnswerProvenanceId = null };
            }

            if (answer.Length > 0 && await store.StoreAsync(chatId, ProvenanceKind.ATTACHMENT, answer, null, CancellationToken.None) is { } answerId)
                attachment = attachment with { AnswerProvenanceId = answerId };

            return attachment;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Failed to store the texts about an attached image. The next request describes it again.");
            return image;
        }
    }

    /// <summary>
    /// Lets a model describe one image, or tells the user why there is no description.
    /// </summary>
    /// <param name="path">The path of the image.</param>
    /// <param name="question">What the model is asked about it besides; empty for nothing in particular.</param>
    /// <param name="isOnlyText">Whether the AI answers without the image when this fails. Otherwise, it still gets the text the chat kept, and the user needs no message.</param>
    /// <param name="run">What all images of the request share.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The filtered text; null when there is none.</returns>
    private async Task<AttachedImageText?> DescribeImageAsync(string path, string question, bool isOnlyText, DescribingRun run, CancellationToken token)
    {
        await run.Slots.WaitAsync(token);
        try
        {
            var outcome = await imageDescriptionService.DescribeAsync(path, question, run.ChatProviderId, run.Restrictions, run.ReportingScope, token);
            if (outcome.TextForModel is { } text)
                return text;

            logger.LogWarning("An attached image could not be described. Issue={Issue}, ImageError={ImageError}, HasKeptText={HasKeptText}", outcome.Issue, outcome.ImageError, !isOnlyText);
            if (isOnlyText)
                await this.ReportFailureAsync(path, outcome);
        }
        catch (Exception exception) when (!token.IsCancellationRequested)
        {
            logger.LogError(exception, "Describing an attached image failed. HasKeptText={HasKeptText}", !isOnlyText);
            if (isOnlyText)
                await messageBus.SendError(new(AppIcons.IMAGE_NOT_SUPPORTED, exception is ProviderRequestException providerException && !run.HidesModelIdentity
                    ? string.Format(TB("The image '{0}' could not be described, so the AI learns nothing about it. The provider reported: '{1}'"), Path.GetFileName(path), providerException.UserMessage)
                    : string.Format(TB("The image '{0}' could not be described, so the AI learns nothing about it."), Path.GetFileName(path))));
        }
        finally
        {
            run.Slots.Release();
        }

        return null;
    }

    private Task ReportFailureAsync(string path, ImageDescriptionOutcome outcome)
    {
        var fileName = Path.GetFileName(path);
        return messageBus.SendError(new(AppIcons.IMAGE_NOT_SUPPORTED, outcome.Issue switch
        {
            ImageDescriptionIssue.IMAGE_NOT_PREPARED => outcome.ImageError.ToUserMessage(fileName),
            ImageDescriptionIssue.NO_PROVIDER => AttachedImageIssue.NO_DESCRIBING_MODEL.MessageForRequest,
            _ => string.Format(TB("The image '{0}' could not be described, so the AI learns nothing about it."), fileName)
        }));
    }

    /// <summary>
    /// What the describing model is asked about the images of a message.
    /// </summary>
    /// <remarks>
    /// Where the messages are what the user wrote, the message itself is the question. An assistant builds its prompts from
    /// its settings and names a question of its own, see ContentText.RuntimeImageQuestion.
    /// </remarks>
    /// <param name="thread">The chat.</param>
    /// <param name="block">The message.</param>
    /// <param name="text">The content of the message.</param>
    /// <returns>The question, or an empty string for a description only.</returns>
    private static string QuestionOf(ChatThread thread, ContentBlock block, ContentText text)
    {
        if (text.RuntimeImageQuestion is { } question)
            return AssistantQuestionOf(question);

        var isQuestion = thread.RuntimeUserMessagesAreQuestions && block is { Role: ChatRole.USER, HideFromUser: false } && text.Text.Length <= MAX_QUESTION_CHARACTERS;
        return isQuestion ? text.Text : string.Empty;
    }

    private static string AssistantQuestionOf(string question) => question.Length <= MAX_ASSISTANT_QUESTION_CHARACTERS ? question : string.Empty;
}