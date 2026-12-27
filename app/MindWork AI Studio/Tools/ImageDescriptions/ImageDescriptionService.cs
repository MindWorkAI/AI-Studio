using AIStudio.AIOperations;
using AIStudio.AIOperations.ImageDescription;
using AIStudio.AIOperations.ImageQuestion;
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
/// A description is made once per image and model, and an answer once per question on top of that. Both are kept for a
/// while, see ImageDescriptionStore. Another question about the same image therefore sends the image again, but the model
/// writes only the answer. The first question costs two requests for that, which run at the same time. A single one for
/// both would be cheaper then, but its description would have read the question, which comes from a chat, and every other
/// chat which comes back to the image would get that description. Each request is sent once more when the model gives no
/// usable answer.<br/><br/>
///
/// One instance serves every chat at once. Whoever asks for the same while a model still works on it waits for that
/// request instead of sending another one, see SharedRequests.
/// </remarks>
public sealed class ImageDescriptionService(SettingsManager settingsManager, AIOperationProviderResolver providerResolver, IAIOperation<ImageDescriptionRequest, ImageDescriptionResult> descriptionOperation, IAIOperation<ImageQuestionRequest, ImageQuestionResult> questionOperation, PromptInjectionGuardService guardService, ILogger<ImageDescriptionService> logger)
{
    private readonly SharedRequests<string, ImageDescriptionResult> runningDescriptions = new();
    private readonly SharedRequests<string, ImageQuestionResult> runningQuestions = new();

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
    /// Describes an image and answers a question about it, or takes what is stored about both.
    /// </summary>
    /// <remarks>
    /// The description comes along with every answer, also when it is stored: it holds the text of the image word for word,
    /// where the filter finds an instruction which the answer alone may only paraphrase. An answer without a description is
    /// therefore worth nothing. A description without the answer still tells what the image shows, so it reaches the caller.
    /// </remarks>
    /// <param name="imagePath">The full path of the image.</param>
    /// <param name="question">What somebody wants to know about the image besides its description; empty for nothing in particular.</param>
    /// <param name="chatProviderId">The ID of the provider of the chat; null or empty for none.</param>
    /// <param name="restrictions">What the chat and the place of the image demand of a provider which sees them.</param>
    /// <param name="reportingScope">The action the image belongs to, which reports what the filter removed.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The filtered description and answer, and what is missing of them.</returns>
    public async Task<ImageDescriptionOutcome> DescribeAsync(string imagePath, string question, string? chatProviderId, ChatRestrictions restrictions, PromptInjectionReportingScope reportingScope, CancellationToken token = default)
    {
        var file = new FileInfo(imagePath);
        if (!file.Exists)
            return ImageDescriptionOutcome.Failed(ImageDescriptionIssue.IMAGE_NOT_PREPARED, ModelImageErrorCode.FILE_NOT_FOUND);

        var image = new FileAttachmentImage(file.Name, file.FullName, file.Length);
        var request = new ImageDescriptionRequest(image, restrictions);
        var choice = providerResolver.Resolve(descriptionOperation, request, ImageDescriptionOperation.GetProviderSettings(settingsManager), GetProviderOptions(chatProviderId, restrictions, settingsManager));
        if (!choice.HasProvider)
            return ImageDescriptionOutcome.Failed(ImageDescriptionIssue.NO_PROVIDER);

        string contentHash;
        try
        {
            contentHash = await FileContentHash.ComputeAsync(file.FullName, token);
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

        var isQuestion = !string.IsNullOrWhiteSpace(question);
        var describing = this.DescribeOrLoadAsync(request, choice.Provider, file, contentHash, token);
        var answering = isQuestion
            ? this.TryAnswerOrLoadAsync(new ImageQuestionRequest(image, question.Trim(), restrictions), choice.Provider, file, contentHash, token)
            : Task.FromResult(ImageQuestionResult.Answered(string.Empty));

        await Task.WhenAll(describing, answering);
        var described = await describing;
        var answered = await answering;
        if (described.ImageError is not ModelImageErrorCode.NONE)
            return ImageDescriptionOutcome.Failed(ImageDescriptionIssue.IMAGE_NOT_PREPARED, described.ImageError);

        if (!described.IsAnswered || described.Image is null)
            return ImageDescriptionOutcome.Failed(ImageDescriptionIssue.NO_USABLE_DESCRIPTION);

        var outcome = await this.FilterAsync(described.Image, answered.Answer, imagePath, reportingScope);
        return answered.IsAnswered ? outcome : outcome with { Issue = ImageDescriptionIssue.NO_USABLE_ANSWER };
    }

    /// <summary>
    /// Takes the stored description of an image, or lets the model describe it and stores what it says.
    /// </summary>
    /// <param name="request">The image.</param>
    /// <param name="provider">The provider whose model describes it.</param>
    /// <param name="file">The image file as it was before its content was hashed.</param>
    /// <param name="contentHash">The SHA-256 of the image file.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The result, unfiltered.</returns>
    private Task<ImageDescriptionResult> DescribeOrLoadAsync(ImageDescriptionRequest request, AIStudio.Settings.Provider provider, FileInfo file, string contentHash, CancellationToken token)
    {
        var key = ImageDescriptionKey.OfDescription(contentHash, provider);
        return this.runningDescriptions.RunAsync(key, sharedToken => this.DescribeOrLoadAsync(key, request, provider, file, sharedToken), token);
    }

    private async Task<ImageDescriptionResult> DescribeOrLoadAsync(string key, ImageDescriptionRequest request, AIStudio.Settings.Provider provider, FileInfo file, CancellationToken token)
    {
        var dataDirectory = SettingsManager.DataDirectory;
        if (!string.IsNullOrWhiteSpace(dataDirectory) && await ImageDescriptionStore.TryLoadDescriptionAsync(dataDirectory, key, DateTimeOffset.UtcNow, logger, token) is { } stored)
        {
            logger.LogInformation("Took the stored description of an image.");
            return ImageDescriptionResult.Answered(stored);
        }

        var result = await this.RunUpToTwiceAsync(descriptionOperation, request, provider, answer => answer is { IsAnswered: false, ImageError: ModelImageErrorCode.NONE }, token);
        if (result is { IsAnswered: true, Image: { } described } && !string.IsNullOrWhiteSpace(dataDirectory) && IsUnchanged(file))
            await ImageDescriptionStore.SaveDescriptionAsync(dataDirectory, key, new StoredImageDescription { Model = provider.Model.Id, Image = described }, logger, token);

        return result;
    }

    /// <summary>
    /// Gets the answer to a question about an image, or none when the provider refuses the request.
    /// </summary>
    /// <remarks>
    /// The description may have arrived all the same, and it is worth more than the answer. When the provider refuses that
    /// one as well, the caller learns why.
    /// </remarks>
    private async Task<ImageQuestionResult> TryAnswerOrLoadAsync(ImageQuestionRequest request, AIStudio.Settings.Provider provider, FileInfo file, string contentHash, CancellationToken token)
    {
        try
        {
            return await this.AnswerOrLoadAsync(request, provider, file, contentHash, token);
        }
        catch (Exception exception) when (!token.IsCancellationRequested)
        {
            logger.LogWarning(exception, "The request for the answer to a question about an image failed, so there is only its description.");
            return ImageQuestionResult.NotAnswered("The request failed.");
        }
    }

    /// <summary>
    /// Takes the stored answer to a question about an image, or asks the model and stores what it says.
    /// </summary>
    /// <param name="request">The image and the question.</param>
    /// <param name="provider">The provider whose model answers it.</param>
    /// <param name="file">The image file as it was before its content was hashed.</param>
    /// <param name="contentHash">The SHA-256 of the image file.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The result, unfiltered.</returns>
    private Task<ImageQuestionResult> AnswerOrLoadAsync(ImageQuestionRequest request, AIStudio.Settings.Provider provider, FileInfo file, string contentHash, CancellationToken token)
    {
        var key = ImageDescriptionKey.OfAnswer(contentHash, request.Question, provider);
        return this.runningQuestions.RunAsync(key, sharedToken => this.AnswerOrLoadAsync(key, request, provider, file, sharedToken), token);
    }

    private async Task<ImageQuestionResult> AnswerOrLoadAsync(string key, ImageQuestionRequest request, AIStudio.Settings.Provider provider, FileInfo file, CancellationToken token)
    {
        var dataDirectory = SettingsManager.DataDirectory;
        if (!string.IsNullOrWhiteSpace(dataDirectory) && await ImageDescriptionStore.TryLoadAnswerAsync(dataDirectory, key, DateTimeOffset.UtcNow, logger, token) is { } stored)
        {
            logger.LogInformation("Took the stored answer to a question about an image.");
            return ImageQuestionResult.Answered(stored);
        }

        var result = await this.RunUpToTwiceAsync(questionOperation, request, provider, answer => answer is { IsAnswered: false, ImageError: ModelImageErrorCode.NONE }, token);
        if (result.IsAnswered && !string.IsNullOrWhiteSpace(dataDirectory) && IsUnchanged(file))
            await ImageDescriptionStore.SaveAnswerAsync(dataDirectory, key, new StoredImageAnswer { Model = provider.Model.Id, Question = request.Question, Answer = result.Answer }, logger, token);

        return result;
    }

    /// <summary>
    /// Runs an AI task about an image, and once more when the model gave no usable answer.
    /// </summary>
    /// <remarks>
    /// Now and then, a model breaks the JSON it is asked for, and the same request may succeed the next time. Without a
    /// description, the AI learns nothing about the image, so a second request is worth its costs. An image which cannot
    /// be prepared stays that way, and a provider which refuses the request throws, so neither is asked again.
    /// </remarks>
    /// <param name="operation">The AI task.</param>
    /// <param name="request">The image, and the question when there is one.</param>
    /// <param name="provider">The provider whose model is asked.</param>
    /// <param name="isUnusable">Whether the model was asked and its answer is of no use.</param>
    /// <param name="token">The cancellation token.</param>
    /// <typeparam name="TRequest">What the AI task works on.</typeparam>
    /// <typeparam name="TResult">What the AI task returns.</typeparam>
    /// <returns>The first usable result, or else the second one.</returns>
    private async Task<TResult> RunUpToTwiceAsync<TRequest, TResult>(IAIOperation<TRequest, TResult> operation, TRequest request, AIStudio.Settings.Provider provider, Func<TResult, bool> isUnusable, CancellationToken token)
    {
        var context = new AIOperationContext(provider);
        var result = await operation.RunAsync(request, context, token);

        // An operation which was canceled answers like one whose model did not:
        token.ThrowIfCancellationRequested();
        if (!isUnusable(result))
            return result;

        logger.LogInformation("The AI operation '{OperationId}' asks the model once more, because its first answer was not usable.", operation.Id);
        result = await operation.RunAsync(request, context, token);
        token.ThrowIfCancellationRequested();
        return result;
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
    /// Filters every text of a description and the answer for prompt injections, in one request.
    /// </summary>
    /// <remarks>
    /// The source is the image file, since whatever the filter finds was written into the image.
    /// </remarks>
    /// <param name="image">The description, as the model wrote it.</param>
    /// <param name="answer">The answer to the question, as the model wrote it; empty for none.</param>
    /// <param name="imagePath">The full path of the image, for the report to the user.</param>
    /// <param name="reportingScope">The action the image belongs to.</param>
    /// <returns>The outcome with any suspicious passages removed.</returns>
    private async Task<ImageDescriptionOutcome> FilterAsync(DescribedImage image, string answer, string imagePath, PromptInjectionReportingScope reportingScope)
    {
        var source = PromptInjectionSource.FileContent(imagePath);
        List<string> texts = [image.Description, image.Text, answer, ..image.Objects.SelectMany(entry => new[] { entry.Name, entry.Count, entry.Details })];
        var filtered = await guardService.SanitizeAsync(texts.Select(text => new PromptInjectionText(text, source)).ToList(), reportingScope);

        const int FIRST_OBJECT = 3;
        const int TEXTS_PER_OBJECT = 3;
        var filteredImage = new DescribedImage
        {
            Description = filtered[0],
            Text = filtered[1],
            Objects = Enumerable.Range(0, image.Objects.Count).Select(index => FIRST_OBJECT + index * TEXTS_PER_OBJECT).Select(start => new DescribedObject
            {
                Name = filtered[start],
                Count = filtered[start + 1],
                Details = filtered[start + 2],
            }).ToList(),
        };

        return new(ImageDescriptionIssue.NONE, ModelImageErrorCode.NONE, filteredImage, filtered[2]);
    }
}