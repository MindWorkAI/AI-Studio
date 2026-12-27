using AIStudio.Provider;
using AIStudio.Provider.OpenAI;
using AIStudio.Settings;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Chat;

public static class ListContentBlockExtensions
{
    /// <param name="blocks">The list of content blocks to process.</param>
    extension(List<ContentBlock> blocks)
    {
        /// <summary>
        /// The answer which the request in progress writes, or null when no request is in progress.
        /// </summary>
        /// <remarks>
        /// Always the last block: the answer is added before its request starts. A finished answer is
        /// none, so that whoever looks at the chat between two requests, such as the estimate of the
        /// tokens, adds nothing to it.
        /// </remarks>
        public ContentText? AnswerBeingWritten => blocks.LastOrDefault() is { Role: ChatRole.AI, Content: ContentText answer } && (answer.InitialRemoteWait || answer.IsStreaming) ? answer : null;

        /// <summary>
        /// Processes a list of content blocks by transforming them into a collection of message results asynchronously.
        /// </summary>
        /// <param name="roleTransformer">A function that transforms each content block into a message result asynchronously.</param>
        /// <param name="provider">The configured provider, whose model is being written to.</param>
        /// <param name="textSubContentFactory">A factory function to create text sub-content.</param>
        /// <param name="imageSubContentFactory">A factory function to create image sub-content from an image prepared for the model.</param>
        /// <param name="token">The cancellation token.</param>
        /// <returns>An asynchronous task that resolves to a list of transformed results.</returns>
        public async Task<IList<IMessageBase>> BuildMessagesAsync(
        AIStudio.Settings.Provider provider,
            Func<ChatRole, string> roleTransformer,
            Func<string, ISubContent> textSubContentFactory,
            Func<PreparedModelImage, ISubContent> imageSubContentFactory,
            CancellationToken token = default)
        {
            //
            // Asked through the configured provider, so that what a person set in their expert settings
            // counts here too. It did not: this path read the automatic answer alone, so somebody who
            // switched image input on saw it work while attaching the picture and saw it ignored while
            // the message was built -- every chat round and every tool round.
            //
            // A model which reads images still gets them only when the request was prepared for that. By
            // default, a message carries a text about each of its images instead, see AttachedImageService.
            //
            var canProcessImages = provider.SupportsImageInput();

            //
            // One report for the whole request: every message of the conversation reads its attached
            // documents anew, all at the same time. Twenty documents must produce one dialog listing
            // all of them, not twenty dialogs in a row. A request without attachments has nothing to
            // report, and needs no scope. The answer lists what was removed as well.
            //
            await using var reportingScope = blocks.Any(block => block.Content is ContentText { FileAttachments.Count: > 0 })
                ? Program.SERVICE_PROVIDER.GetRequiredService<PromptInjectionGuardService>().BeginAction(recordInto: blocks.AnswerBeingWritten)
                : null;

            // The user heard about the names of earlier attachments with the message which brought them:
            var messageToAnswer = blocks.LastOrDefault(block => block.Role is ChatRole.USER);

            var messageTaskList = new List<Task<IMessageBase>>(blocks.Count);
            foreach (var block in blocks)
            {
                //
                // The answer being written right now is no message of the conversation yet. What it holds
                // so far, the text the model wrote before a tool call, travels with that call in the tool
                // conversation of its request, see ChatCompletionToolCallingAdapter, which builds the
                // messages anew for every round. Sent here as well, the model read its own words twice.
                //
                if (block.Content is { IsStreaming: true })
                    continue;

                switch (block.Content)
                {
                    // The attached images themselves go along, because the request was prepared for that:
                    case ContentText text when block.ContentType is ContentType.TEXT && !string.IsNullOrWhiteSpace(text.Text) && canProcessImages && text.RuntimePreparedImages.Delivery is ImageDelivery.NATIVE && text.FileAttachments.ContainsImages():
                        messageTaskList.Add(CreateMultimodalMessageAsync(block, text));
                        break;

                    // The regular case: a message without images, or with what the model gets to read about them:
                    case ContentText text when block.ContentType is ContentType.TEXT && !string.IsNullOrWhiteSpace(text.Text):
                        messageTaskList.Add(CreateTextMessageAsync(block, text));
                        break;
                }
            }

            // Await all messages:
            await Task.WhenAll(messageTaskList);
        
            // Select all results:
            return messageTaskList.Select(n => n.Result).ToList();
        
            // Local function to create a text message asynchronously.
            Task<IMessageBase> CreateTextMessageAsync(ContentBlock block, ContentText text)
            {
                return Task.Run(async () => new TextMessage
                {
                    Role = roleTransformer(block.Role),
                    Content = await PrepareTextAsync(block, text),
                } as IMessageBase);
            }
        
            // Local function to create a multimodal message asynchronously.
            Task<IMessageBase> CreateMultimodalMessageAsync(ContentBlock block, ContentText text)
            {
                return Task.Run(async () =>
                {
                    var images = await Task.WhenAll(text.FileAttachments
                        .Where(x => x is { IsImage: true, Exists: true })
                        .Cast<FileAttachmentImage>()
                        .Select(CreateImageSubContentAsync));
                
                    return new MultimodalMessage
                    {
                        Role = roleTransformer(block.Role),
                        Content =
                        [
                            textSubContentFactory(await PrepareTextAsync(block, text)),
                            ..images.OfType<ISubContent>(),
                        ]
                    } as IMessageBase;
                });
            }

            //
            // Local function to prepare the text of one message. An earlier answer of the model gets the
            // note of the tools and sources it rested on in front, see ToolCallHistoryNote.TextForModel.
            //
            async Task<string> PrepareTextAsync(ContentBlock block, ContentText text) => ToolCallHistoryNote.TextForModel(block, await text.PrepareTextContentForAI(reportingScope, namesWereReported: !ReferenceEquals(block, messageToAnswer)));

            //
            // Local function to prepare one image for the model. An image which cannot be prepared
            // stays out of the message, and the user learns why. It used to go along as an image
            // without data, which the providers refuse together with the whole request.
            //
            async Task<ISubContent?> CreateImageSubContentAsync(FileAttachmentImage image)
            {
                var prepared = await Program.SERVICE_PROVIDER.GetRequiredService<ModelImageService>().PrepareAsync(image, provider, token);
                if (prepared.IsPrepared)
                    return imageSubContentFactory(prepared);

                await MessageBus.INSTANCE.SendError(new(AppIcons.IMAGE_NOT_SUPPORTED, prepared.ErrorCode.ToUserMessage(image.FileName)));
                return null;
            }
        }

        /// <summary>
        /// Processes a list of content blocks using direct image URL format to create message results asynchronously.
        /// </summary>
        /// <param name="provider">The configured provider, whose model is being written to.</param>
        /// <returns>An asynchronous task that resolves to a list of transformed message results.</returns>
        /// <remarks>
        /// Uses direct image URL format where the image data is placed directly in the image_url field:
        /// <code>
        /// { "type": "image_url", "image_url": "data:image/jpeg;base64,..." }
        /// </code>
        /// This format is used by OpenAI, Mistral, and Ollama.
        /// </remarks>
        public async Task<IList<IMessageBase>> BuildMessagesUsingDirectImageUrlAsync(
        AIStudio.Settings.Provider provider) => await blocks.BuildMessagesAsync(
                provider,
                StandardRoleTransformer,
                StandardTextSubContentFactory,
                DirectImageSubContentFactory);

        /// <summary>
        /// Processes a list of content blocks using nested image URL format to create message results asynchronously.
        /// </summary>
        /// <param name="provider">The configured provider, whose model is being written to.</param>
        /// <returns>An asynchronous task that resolves to a list of transformed message results.</returns>
        /// <remarks>
        /// Uses nested image URL format where the image data is wrapped in an object:
        /// <code>
        /// { "type": "image_url", "image_url": { "url": "data:image/jpeg;base64,..." } }
        /// </code>
        /// This format is used by LM Studio, VLLM, llama.cpp, and other OpenAI-compatible providers.
        /// </remarks>
        public async Task<IList<IMessageBase>> BuildMessagesUsingNestedImageUrlAsync(
        AIStudio.Settings.Provider provider) => await blocks.BuildMessagesAsync(
                provider,
                StandardRoleTransformer,
                StandardTextSubContentFactory,
                NestedImageSubContentFactory);
    }

    private static ISubContent StandardTextSubContentFactory(string text) => new SubContentText
    {
        Text = text,
    };

    private static ISubContent DirectImageSubContentFactory(PreparedModelImage image) => new SubContentImageUrl
    {
        ImageUrl = image.ToDataUrl(),
    };

    private static ISubContent NestedImageSubContentFactory(PreparedModelImage image) => new SubContentImageUrlNested
    {
        ImageUrl = new SubContentImageUrlData
        {
            Url = image.ToDataUrl(),
        },
    };

    private static string StandardRoleTransformer(ChatRole role) => role switch
    {
        ChatRole.USER => "user",
        ChatRole.AI => "assistant",
        ChatRole.AGENT => "assistant",
        ChatRole.SYSTEM => "system",

        _ => "user",
    };
}