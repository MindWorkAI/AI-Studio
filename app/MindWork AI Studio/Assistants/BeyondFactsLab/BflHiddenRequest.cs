using AIStudio.Chat;
using AIStudio.Provider;

namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// Sends a request which the person never sees, in a hidden copy of a conversation of the lab, e.g., for a work state
/// or a result, or in a hidden chat of its own, e.g., for a research agent.
/// </summary>
/// <remarks>
/// The copy carries the system prompt and the messages of the conversation, so the model knows all the step knows; its
/// first message carries the images of the material and the guidelines of the organization, as in the conversation.
/// The lab never stores it, and the conversation itself stays as it is.
/// </remarks>
public static class BflHiddenRequest
{
    private static string TA(string fallbackEN) => Tools.PluginSystem.I18N.I.TA(fallbackEN, typeof(BflHiddenRequest).Namespace, nameof(BflHiddenRequest));

    /// <summary>
    /// Sends a request in the hidden copy of a conversation and waits for the whole answer.
    /// </summary>
    /// <remarks>
    /// Fails when the provider ended the answer early, see ThrowIfEndedEarly.
    /// </remarks>
    /// <param name="hidden">The hidden copy of the conversation, which keeps the request and the answer.</param>
    /// <param name="provider">The provider which answers.</param>
    /// <param name="text">The request.</param>
    /// <param name="images">The images of the material, which go along with the first message.</param>
    /// <param name="organizationRules">The guidelines of the organization, which go along with the first message; empty without any.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The answer, empty when the provider failed.</returns>
    public static async Task<string> AskAsync(ChatThread hidden, AIStudio.Settings.Provider provider, string text, IReadOnlyList<FileAttachmentImage> images, string organizationRules, CancellationToken token)
    {
        var answer = await AskForAnswerAsync(hidden, provider, text, images, organizationRules, token);
        ThrowIfEndedEarly(answer, token);
        return answer.Text;
    }

    /// <summary>
    /// Fails when the provider ended an answer before the model was done with it, unless the person stopped the request.
    /// </summary>
    /// <remarks>
    /// Nobody sees the answer of a hidden request, nor the notice below it. Stored as a result, an incomplete answer
    /// would replace an earlier complete one, and a declined one would vanish without a word. So the request counts as
    /// failed: what the lab stored before stays, and the person reads the reason.
    /// </remarks>
    /// <param name="answer">The answer.</param>
    /// <param name="token">The cancellation token of the request.</param>
    public static void ThrowIfEndedEarly(ContentText answer, CancellationToken token)
    {
        if (answer.EarlyEnd is { } earlyEnd && !token.IsCancellationRequested)
            throw new ProviderRequestException(ProviderRequestFailureReason.ANSWER_ENDED_EARLY, $"{earlyEnd.Reason.ResultFailure} {TA("Please try again, or try another provider.")}");
    }

    /// <summary>
    /// Sends a request in a hidden chat and waits for the whole answer, together with what the tools did meanwhile.
    /// </summary>
    /// <remarks>
    /// The answer may have ended early. A caller which stores it calls ThrowIfEndedEarly first.
    /// </remarks>
    /// <param name="hidden">The hidden chat, which keeps the request and the answer.</param>
    /// <param name="provider">The provider which answers.</param>
    /// <param name="text">The request.</param>
    /// <param name="images">The images of the material, which go along with the first message.</param>
    /// <param name="organizationRules">The guidelines of the organization, which go along with the first message; empty without any.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The answer with the calls of the tools and their sources; its text is empty when the provider failed.</returns>
    public static async Task<ContentText> AskForAnswerAsync(ChatThread hidden, AIStudio.Settings.Provider provider, string text, IReadOnlyList<FileAttachmentImage> images, string organizationRules, CancellationToken token)
    {
        var request = new ContentText { Text = text };
        hidden.Blocks.Add(new ContentBlock
        {
            Time = DateTimeOffset.Now,
            ContentType = ContentType.TEXT,
            Role = ChatRole.USER,
            Content = request,
            HideFromUser = true
        });

        var answer = new ContentText { InitialRemoteWait = true };
        hidden.Blocks.Add(new ContentBlock
        {
            Time = DateTimeOffset.Now,
            ContentType = ContentType.TEXT,
            Role = ChatRole.AI,
            Content = answer,
            HideFromUser = true
        });

        await answer.CreateFromProviderAsync(provider.CreateProvider(), provider.Model, request, BflConversationService.ForRequest(hidden, images, organizationRules), token);
        return answer;
    }
}