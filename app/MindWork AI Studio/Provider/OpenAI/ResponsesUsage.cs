// ReSharper disable ClassNeverInstantiated.Global
using System.Text.Json;

namespace AIStudio.Provider.OpenAI;

/// <summary>
/// What OpenAI reports a Responses API call cost, as it closes the stream.
/// </summary>
/// <remarks>
/// The input tokens are the whole request. What the API took from its cache is a share of them,
/// not an addition to them, which is why that detail stays unread. Read on 2026-09-24 at
/// https://developers.openai.com/api/docs/guides/prompt-caching.
///
/// What the model wrote is read apart from that, as OutputTokenUsage: no later request carries the
/// thinking, so it says nothing about the size of the conversation, cf. TokenUsage.
/// </remarks>
public sealed record ResponsesUsage
{
    /// <summary>
    /// What everything sent to the model cost, the cached part included.
    /// </summary>
    public int? InputTokens { get; set; }

    /// <summary>
    /// What the model wrote, its thinking included.
    /// </summary>
    public JsonElement? OutputTokens { get; set; }

    /// <summary>
    /// The shares of the output, the thinking among them.
    /// </summary>
    public JsonElement? OutputTokensDetails { get; set; }

    /// <summary>
    /// States what the model wrote, as far as this block tells.
    /// </summary>
    /// <remarks>
    /// Also right after a hosted tool, which adds to the input only, cf. ResponsesResponse.GetUsage.
    /// </remarks>
    /// <returns>The output, or OutputTokenUsage.UNKNOWN when the block states nothing about it.</returns>
    public OutputTokenUsage ToOutputTokenUsage() => new(this.OutputTokens.ReadTokens(), this.OutputTokensDetails.Find("reasoning_tokens").ReadTokens());

    /// <summary>
    /// States what this block reports, as far as it can be believed.
    /// </summary>
    /// <remarks>
    /// Whether the block describes the request at all is not decided here but by the response
    /// around it, cf. ResponsesResponse.
    /// </remarks>
    /// <returns>The usage, or TokenUsage.UNKNOWN when the block states nothing usable.</returns>
    public TokenUsage ToTokenUsage() => TokenUsage.OfReported(this.InputTokens);
}