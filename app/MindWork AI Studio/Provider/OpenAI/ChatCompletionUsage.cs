// ReSharper disable ClassNeverInstantiated.Global
using System.Text.Json;

namespace AIStudio.Provider.OpenAI;

/// <summary>
/// What an OpenAI-compatible provider reports a chat completion cost.
/// </summary>
/// <remarks>
/// The number is optional because this is somebody else's JSON: the block arrives only when the
/// request asked for it, and the providers which follow the shape loosely leave fields out. Reading
/// it is one thing, believing it another -- TokenUsage.OfReported decides that.
///
/// What the model wrote is read apart from that, as OutputTokenUsage: no later request carries the
/// thinking, so it says nothing about the size of the conversation, cf. TokenUsage.
/// </remarks>
public sealed record ChatCompletionUsage
{
    /// <summary>
    /// What everything sent to the model cost.
    /// </summary>
    public int? PromptTokens { get; set; }

    /// <summary>
    /// What the model wrote, at some providers without its thinking, see ToOutputTokenUsage.
    /// </summary>
    public JsonElement? CompletionTokens { get; set; }

    /// <summary>
    /// What the provider says the prompt and everything the model wrote cost together.
    /// </summary>
    public JsonElement? TotalTokens { get; set; }

    /// <summary>
    /// The shares of the completion, the thinking among them where a provider knows it.
    /// </summary>
    public JsonElement? CompletionTokensDetails { get; set; }

    /// <summary>
    /// States what the model wrote, as far as this block tells.
    /// </summary>
    /// <remarks>
    /// Most providers count the thinking as part of the completion. Google and xAI do not: there, the
    /// total exceeds the prompt and the completion by exactly the thinking, and Google names it nowhere
    /// else. So whatever the total has on top belongs to the output as well. Read off an answer of
    /// Gemini 3.7 Flash on 2027-01-01 and off an example in the documentation of xAI.
    /// </remarks>
    /// <returns>The output, or OutputTokenUsage.UNKNOWN when the block states nothing about it.</returns>
    public OutputTokenUsage ToOutputTokenUsage()
    {
        var completionTokens = this.CompletionTokens.ReadTokens();
        var thinkingTokens = this.CompletionTokensDetails.Find("reasoning_tokens").ReadTokens();
        var writtenTokens = this.PromptTokens > 0 ? this.TotalTokens.ReadTokens() - this.PromptTokens : null;
        if (writtenTokens is not { } allTokens || allTokens <= (completionTokens ?? 0))
            return new(completionTokens, thinkingTokens);

        return new(allTokens, thinkingTokens is > 0 ? thinkingTokens : allTokens - completionTokens);
    }

    /// <summary>
    /// States what this block reports, as far as it can be believed.
    /// </summary>
    /// <remarks>
    /// The one way from the wire to a usage, shared by every stream line which carries this block,
    /// so that what counts as believable is decided in a single place.
    /// </remarks>
    /// <returns>The usage, or TokenUsage.UNKNOWN when the block states nothing usable.</returns>
    public TokenUsage ToTokenUsage() => TokenUsage.OfReported(this.PromptTokens);
}