using AIStudio.AIOperations;
using AIStudio.AIOperations.ImageDescription;
using AIStudio.Chat;
using AIStudio.Settings;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Security;

namespace AIStudio.Tools.ImageDescriptions;

/// <summary>
/// Turns an image into words which may reach the model of a chat.
/// </summary>
/// <remarks>
/// The filter against prompt injections reads text only, so an image from a folder of the user never goes to a model
/// which has tools or a conversation. The AI task which describes images sees it instead, see ImageDescriptionOperation,
/// and this service filters whatever that task wrote, stored or new. It is the only way from an image to the result of
/// a tool. The filter finds an instruction which the image spells out, since the AI task copies it word by word. It may
/// miss one which the AI task put into its own words, or which made it describe something else.<br/><br/>
///
/// A description is made once per image, question, and model, and kept for a while, see ImageDescriptionStore. The
/// service keeps nothing of a call itself, so one instance serves every chat at once.
/// </remarks>
public sealed class ImageDescriptionService(SettingsManager settingsManager, AIOperationProviderResolver providerResolver, IAIOperation<ImageDescriptionRequest, ImageDescriptionResult> operation, PromptInjectionGuardService guardService, ILogger<ImageDescriptionService> logger)
{
    /// <summary>
    /// The providers which may describe an image, besides the one of the AI task: the one of the chat, then the
    /// app-wide default.
    /// </summary>
    /// <remarks>
    /// The minimum confidence of the AI task applies to all of them. So do the restrictions: the question comes from the
    /// chat, and the image may lie in a data source. A model which accepts no images is passed over, so a chat whose
    /// model reads text only still gets a description from the app-wide default.
    /// </remarks>
    /// <param name="chatProviderId">The ID of the provider of the chat; null or empty for none.</param>
    /// <param name="restrictions">What the chat and the place of the image demand of a provider which sees them.</param>
    /// <param name="settingsManager">The settings.</param>
    /// <returns>The options.</returns>
    public static AIOperationProviderOptions GetProviderOptions(string? chatProviderId, ChatRestrictions restrictions, SettingsManager settingsManager) => new()
    {
        FallbackProviderIds = [chatProviderId, settingsManager.AppDefaultProviderId],
        OwnMinimumConfidenceAppliesToFallbacks = true,
        CheckProvider = provider =>
        {
            if (!restrictions.IsLLMProviderAllowed(provider))
                return AIOperationProviderIssue.NOT_ALLOWED_FOR_CONTENT;

            return provider.SupportsImageInput() ? AIOperationProviderIssue.NONE : AIOperationProviderIssue.IMAGES_NOT_SUPPORTED;
        },
    };

    /// <summary>
    /// Tells in advance which provider would describe an image.
    /// </summary>
    /// <param name="chatProviderId">The ID of the provider of the chat; null or empty for none.</param>
    /// <param name="restrictions">What the chat and the place of the image demand of a provider which sees them.</param>
    /// <returns>The choice, with the reasons why the others were not chosen.</returns>
    public AIOperationProviderChoice PreviewProvider(string? chatProviderId, ChatRestrictions restrictions) =>
        providerResolver.Preview(ImageDescriptionOperation.GetProviderSettings(settingsManager), restrictions.ProviderConfidence, GetProviderOptions(chatProviderId, restrictions, settingsManager));

    /// <summary>
    /// Describes an image, or takes the stored description of the same image, question, and model.
    /// </summary>
    /// <param name="imagePath">The full path of the image.</param>
    /// <param name="question">What somebody wants to know about the image besides its description; empty for nothing in particular.</param>
    /// <param name="chatProviderId">The ID of the provider of the chat; null or empty for none.</param>
    /// <param name="restrictions">What the chat and the place of the image demand of a provider which sees them.</param>
    /// <param name="reportingScope">The action the image belongs to, which reports what the filter removed.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The filtered description, or why there is none.</returns>
    public async Task<ImageDescriptionOutcome> DescribeAsync(string imagePath, string question, string? chatProviderId, ChatRestrictions restrictions, PromptInjectionReportingScope reportingScope, CancellationToken token = default)
    {
        var file = new FileInfo(imagePath);
        if (!file.Exists)
            return ImageDescriptionOutcome.Failed(ImageDescriptionIssue.IMAGE_NOT_PREPARED, ModelImageErrorCode.FILE_NOT_FOUND);

        var request = new ImageDescriptionRequest(new FileAttachmentImage(file.Name, file.FullName, file.Length), question, restrictions);
        var choice = providerResolver.Resolve(operation, request, ImageDescriptionOperation.GetProviderSettings(settingsManager), GetProviderOptions(chatProviderId, restrictions, settingsManager));
        if (!choice.HasProvider)
            return ImageDescriptionOutcome.Failed(ImageDescriptionIssue.NO_PROVIDER);

        string key;
        try
        {
            key = ImageDescriptionKey.Of(await FileContentHash.ComputeAsync(file.FullName, token), question, choice.Provider);
        }
        catch (FileNotFoundException)
        {
            return ImageDescriptionOutcome.Failed(ImageDescriptionIssue.IMAGE_NOT_PREPARED, ModelImageErrorCode.FILE_NOT_FOUND);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "An image cannot be read for its description.");
            return ImageDescriptionOutcome.Failed(ImageDescriptionIssue.IMAGE_NOT_PREPARED, ModelImageErrorCode.FILE_NOT_READABLE);
        }

        var dataDirectory = SettingsManager.DataDirectory;
        if (!string.IsNullOrWhiteSpace(dataDirectory) && await ImageDescriptionStore.TryLoadAsync(dataDirectory, key, DateTimeOffset.UtcNow, logger, token) is { } stored)
        {
            logger.LogInformation("Took the stored description of an image.");
            return new(ImageDescriptionIssue.NONE, ModelImageErrorCode.NONE, await this.FilterAsync(stored, imagePath, reportingScope), true);
        }

        var result = await operation.RunAsync(request, new AIOperationContext(choice.Provider), token);

        // An operation which was canceled answers like one whose model did not:
        token.ThrowIfCancellationRequested();
        if (result.ImageError is not ModelImageErrorCode.NONE)
            return ImageDescriptionOutcome.Failed(ImageDescriptionIssue.IMAGE_NOT_PREPARED, result.ImageError);

        if (!result.IsAnswered || result.Image is null)
            return ImageDescriptionOutcome.Failed(ImageDescriptionIssue.NO_USABLE_ANSWER);

        if (!string.IsNullOrWhiteSpace(dataDirectory) && IsUnchanged(file))
            await ImageDescriptionStore.SaveAsync(dataDirectory, key, new StoredImageDescription { Model = choice.Provider.Model.Id, Question = question.Trim(), Image = result.Image }, logger, token);

        return new(ImageDescriptionIssue.NONE, ModelImageErrorCode.NONE, await this.FilterAsync(result.Image, imagePath, reportingScope), false);
    }

    /// <summary>
    /// Whether an image is still the file it was before its content was hashed.
    /// </summary>
    /// <remarks>
    /// Another program may have saved the image meanwhile. The model then saw another picture than the one the key names,
    /// and everybody who asks about the old picture later would get the description of the new one.
    /// </remarks>
    /// <param name="before">The file as it was before.</param>
    private static bool IsUnchanged(FileInfo before)
    {
        var now = new FileInfo(before.FullName);
        return now.Exists && now.Length == before.Length && now.LastWriteTimeUtc == before.LastWriteTimeUtc;
    }

    /// <summary>
    /// Filters every text of a description for prompt injections, in one request.
    /// </summary>
    /// <remarks>
    /// The source is the image file, since whatever the filter finds was written into the image.
    /// </remarks>
    /// <param name="image">The description, as the model wrote it.</param>
    /// <param name="imagePath">The full path of the image, for the report to the user.</param>
    /// <param name="reportingScope">The action the image belongs to.</param>
    /// <returns>The description with any suspicious passages removed.</returns>
    private async Task<DescribedImage> FilterAsync(DescribedImage image, string imagePath, PromptInjectionReportingScope reportingScope)
    {
        var source = PromptInjectionSource.FileContent(imagePath);
        List<string> texts = [image.Description, image.Text, image.Answer, ..image.Objects.SelectMany(entry => new[] { entry.Name, entry.Count, entry.Details })];
        var filtered = await guardService.SanitizeAsync(texts.Select(text => new PromptInjectionText(text, source)).ToList(), reportingScope);

        const int FIRST_OBJECT = 3;
        const int TEXTS_PER_OBJECT = 3;
        return new DescribedImage
        {
            Description = filtered[0],
            Text = filtered[1],
            Answer = filtered[2],
            Objects = Enumerable.Range(0, image.Objects.Count).Select(index => FIRST_OBJECT + index * TEXTS_PER_OBJECT).Select(start => new DescribedObject
            {
                Name = filtered[start],
                Count = filtered[start + 1],
                Details = filtered[start + 2],
            }).ToList(),
        };
    }
}