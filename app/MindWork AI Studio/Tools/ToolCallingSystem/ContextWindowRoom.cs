using AIStudio.Chat;
using AIStudio.Chat.Compression;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tools.Services;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Measures how much room a running answer has left in the context window of its model.
/// </summary>
/// <remarks>
/// For a tool which may bring more into the conversation than its own limit, as long as the model can read it, such as
/// Read Web Page with a whole document. The room ends at the share of the window from which AI Studio asks before it
/// sends, see ChatCompressionOptions.ShareToAsk, and not at the end of the window: the model still has to answer, and
/// the user to ask the next question.<br/><br/>
///
/// The conversation is counted as the next round of the request carries it: the system prompt, the tools the model knows by now,
/// every message with its attachments, the answer being written, and the tool conversation of the request so far,
/// which the loop publishes into the thread, see ContentText.PendingToolConversation. What a provider reported for an
/// earlier answer does not count, since its number leaves out the running request.<br/><br/>
///
/// The count shares the cache of the chat, see ConversationTokenCounter, which counted most of the conversation while
/// the user wrote the message. Only what grows is measured again, and the chat measures its draft once more afterward.
/// </remarks>
/// <param name="tokenCounter">Counts the conversation.</param>
/// <param name="logger">Notes why nothing could be measured.</param>
public sealed class ContextWindowRoom(ConversationTokenCounter tokenCounter, ILogger<ContextWindowRoom> logger)
{
    /// <summary>
    /// Measures the room left for the result of a tool call.
    /// </summary>
    /// <param name="context">The context of the call, with its chat, the settings of its provider, and the tools offered.</param>
    /// <param name="token">Ends the count when nobody needs it anymore.</param>
    /// <returns>
    /// The tokens left before the share of the window from which AI Studio asks before it sends, zero when nothing is
    /// left, or why nobody knows: the window of the model is unknown, the conversation could not be counted, or the
    /// call has no provider.
    /// </returns>
    public async Task<MeasuredRoom> MeasureAsync(ToolExecutionContext context, CancellationToken token)
    {
        var provider = context.ProviderSettings;
        if (provider.UsedLLMProvider is LLMProviders.NONE)
            return MeasuredRoom.Unmeasured(UnmeasuredRoomReason.NO_PROVIDER);

        try
        {
            var window = provider.GetModelProfile().Context;
            if (!window.IsKnown || window.DefaultTokens <= 0)
                return MeasuredRoom.Unmeasured(UnmeasuredRoomReason.UNKNOWN_CONTEXT_WINDOW);

            //
            // Built rather than prepared: preparing the system prompt changes the thread, which belongs to the request.
            // A stop may remove the answer while this runs; the count then fails, and nobody knows the room:
            //
            var thread = context.ChatThread;
            // The instructions of a tool loaded meanwhile stand in the result which brought it, not in the system prompt:
            var systemPrompt = thread.BuildSystemPrompt(context.SettingsManager, context.Offer.ToolsAtStart.Select(tool => tool.Definition)).Text;
            var parts = ConversationParts.Of(thread, systemPrompt, string.Empty, null, imageCheck: null, context.Offer.ToolsInContext.Select(tool => tool.Definition));
            var counted = await tokenCounter.CountAsync(provider, parts, ReportedHistory.UNKNOWN, token);
            if (!counted.IsKnown)
                return MeasuredRoom.Unmeasured(UnmeasuredRoomReason.NOT_COUNTED);

            var shareToAsk = ChatCompressionOptions.Of(context.SettingsManager.ConfigurationData.ChatCompression).ShareToAsk;
            var limit = (long)Math.Floor(window.DefaultTokens * shareToAsk);
            return MeasuredRoom.Of((int)Math.Max(0, limit - counted.Tokens));
        }
        catch (OperationCanceledException)
        {
            return MeasuredRoom.Unmeasured(UnmeasuredRoomReason.NOT_COUNTED);
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Could not measure the room left in the context window for the result of the tool '{ToolId}'.", context.Definition.Id);
            return MeasuredRoom.Unmeasured(UnmeasuredRoomReason.NOT_COUNTED);
        }
    }

    /// <summary>
    /// Counts a text with the tokenizer which measures the room, such as the text of a document a tool read.
    /// </summary>
    /// <param name="context">The context of the call, with the settings of its provider.</param>
    /// <param name="text">The text.</param>
    /// <param name="token">Ends the count when nobody needs it anymore.</param>
    /// <returns>The tokens of the text, or null when it could not be counted.</returns>
    public async Task<int?> CountAsync(ToolExecutionContext context, string text, CancellationToken token)
    {
        if (context.ProviderSettings.UsedLLMProvider is LLMProviders.NONE)
            return null;

        try
        {
            return await tokenCounter.CountTextAsync(context.ProviderSettings, text, token);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Could not count the text of the result of the tool '{ToolId}'.", context.Definition.Id);
            return null;
        }
    }
}