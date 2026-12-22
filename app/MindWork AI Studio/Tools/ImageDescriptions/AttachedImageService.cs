using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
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
/// sends no image, rather than an unfiltered one.
/// </remarks>
public sealed class AttachedImageService(SettingsManager settingsManager, ImageDescriptionService imageDescriptionService, PromptInjectionGuardService guardService, MessageBus messageBus, ILogger<AttachedImageService> logger)
{
    /// <summary>
    /// What describing the images of one request shares.
    /// </summary>
    /// <param name="ChatProviderId">The ID of the provider of the chat.</param>
    /// <param name="Restrictions">What a model has to meet which describes the images.</param>
    /// <param name="ReportingScope">The action which reports what the filter removed.</param>
    /// <param name="Slots">Lets only a few images be described at the same time.</param>
    private sealed record DescribingRun(string ChatProviderId, ChatRestrictions Restrictions, PromptInjectionReportingScope ReportingScope, SemaphoreSlim Slots);

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(AttachedImageService).Namespace, nameof(AttachedImageService));

    /// <summary>
    /// How many images of a request are described at the same time: enough to save the user time, few enough for the rate
    /// limits of a provider and for a server which runs its model on its own.
    /// </summary>
    private const int MAX_IMAGES_AT_ONCE = 3;

    /// <summary>
    /// How long a message may be to go along as the question about its images. A longer one holds more than a question,
    /// e.g., a pasted document, and the describing model would read all of it once per image.
    /// </summary>
    internal const int MAX_QUESTION_CHARACTERS = 4_000;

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
                var choice = imageDescriptionService.PreviewProvider(provider.Id, this.RestrictionsForDescribing(provider, restrictions, component));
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
    /// <param name="within">The action the request belongs to, which reports what the filter removed; null when it is one of its own.</param>
    /// <param name="token">The cancellation token.</param>
    public async Task PrepareAsync(ChatThread thread, AIStudio.Settings.Provider provider, PromptInjectionReportingScope? within = null, CancellationToken token = default)
    {
        var blocks = thread.Blocks.Where(block => block is { ContentType: ContentType.TEXT, Content: ContentText { IsStreaming: false } text } && !string.IsNullOrWhiteSpace(text.Text) && text.FileAttachments.ContainsImages()).ToList();
        if (blocks.Count is 0)
            return;

        // Until everything is decided, no image leaves AI Studio, whatever an earlier request decided:
        foreach (var block in blocks)
            TextOf(block).RuntimePreparedImages = PreparedImages.NOT_PREPARED;

        var restrictions = thread.CaptureRestrictions();
        var check = thread.RuntimeImagesAreNative
            ? new AttachedImageCheck(ImageDelivery.NATIVE, AttachedImageIssue.NONE, AIStudio.Settings.Provider.NONE)
            : this.Check(provider, restrictions, thread.RuntimeComponent);

        if (check.Delivery is ImageDelivery.DESCRIBED)
        {
            await using var reportingScope = guardService.BeginAction(within);
            await this.DescribeAsync(blocks, thread, provider, this.RestrictionsForDescribing(provider, restrictions, thread.RuntimeComponent), reportingScope, token);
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

    private static ContentText TextOf(ContentBlock block) => (ContentText)block.Content!;

    /// <summary>
    /// What a model has to meet which describes the attached images of a chat.
    /// </summary>
    /// <remarks>
    /// The user chose the provider of the chat for its content, and the images belong to it. A model of a less trusted
    /// provider must not see them just because the one of the chat reads no images. That counts for the model of the AI
    /// task as well.
    /// </remarks>
    /// <param name="provider">The provider of the chat.</param>
    /// <param name="restrictions">What the chat demands of a provider which sees its content.</param>
    /// <param name="component">The component the chat runs in.</param>
    private ChatRestrictions RestrictionsForDescribing(AIStudio.Settings.Provider provider, ChatRestrictions restrictions, Components component) => restrictions
        .StricterOf(ChatRestrictions.NONE with { ProviderConfidence = provider.GetConfidenceLevel(settingsManager) })
        .StricterOf(ChatRestrictions.NONE with { ProviderConfidence = settingsManager.GetMinimumConfidenceLevel(component) });

    /// <summary>
    /// Gets the descriptions of all images and notes them on their messages.
    /// </summary>
    private async Task DescribeAsync(IReadOnlyList<ContentBlock> blocks, ChatThread thread, AIStudio.Settings.Provider provider, ChatRestrictions restrictions, PromptInjectionReportingScope reportingScope, CancellationToken token)
    {
        using var slots = new SemaphoreSlim(MAX_IMAGES_AT_ONCE);
        var run = new DescribingRun(provider.Id, restrictions, reportingScope, slots);
        var number = 1;
        var messages = new List<Task>(blocks.Count);
        foreach (var block in blocks)
        {
            var text = TextOf(block);
            messages.Add(this.DescribeImagesOfAsync(text, QuestionOf(thread, block, text), number, run, token));
            number += text.AttachedImages.Count;
        }

        await Task.WhenAll(messages);
    }

    private async Task DescribeImagesOfAsync(ContentText text, string question, int firstNumber, DescribingRun run, CancellationToken token)
    {
        var paths = text.AttachedImages.Select(image => image.FilePath).Distinct(StringComparer.Ordinal).ToList();
        var texts = await Task.WhenAll(paths.Select(path => this.DescribeImageAsync(path, question, run, token)));
        text.RuntimePreparedImages = new PreparedImages(ImageDelivery.DESCRIBED, firstNumber, paths.Zip(texts)
            .Where(pair => pair.Second is not null)
            .ToDictionary(pair => pair.First, pair => pair.Second!, StringComparer.Ordinal));
    }

    /// <summary>
    /// Gets the text about one image, or tells the user why there is none.
    /// </summary>
    /// <returns>The filtered text; null when the image stays out of the request.</returns>
    private async Task<AttachedImageText?> DescribeImageAsync(string path, string question, DescribingRun run, CancellationToken token)
    {
        await run.Slots.WaitAsync(token);
        try
        {
            var outcome = await imageDescriptionService.DescribeAsync(path, question, run.ChatProviderId, run.Restrictions, run.ReportingScope, token);
            if (outcome.Image is { } image)
                return new AttachedImageText(DescribedImageText.WriteForModel(image), outcome.Answer);

            logger.LogWarning("An attached image has no description, so it stays out of the request. Issue={Issue}, ImageError={ImageError}", outcome.Issue, outcome.ImageError);
            await this.ReportFailureAsync(path, outcome);
        }
        catch (Exception exception) when (!token.IsCancellationRequested)
        {
            logger.LogError(exception, "Describing an attached image failed, so it stays out of the request.");
            await messageBus.SendError(new(AppIcons.IMAGE_NOT_SUPPORTED, exception is ProviderRequestException providerException
                ? string.Format(TB("The image '{0}' could not be described, so the AI answers without it. The provider reported: '{1}'"), Path.GetFileName(path), providerException.UserMessage)
                : string.Format(TB("The image '{0}' could not be described, so the AI answers without it."), Path.GetFileName(path))));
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
            _ => string.Format(TB("The image '{0}' could not be described, so the AI answers without it."), fileName)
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
        var question = text.RuntimeImageQuestion;
        if (question.Length is 0 && thread.RuntimeUserMessagesAreQuestions && block is { Role: ChatRole.USER, HideFromUser: false })
            question = text.Text;

        return question.Length <= MAX_QUESTION_CHARACTERS ? question : string.Empty;
    }
}