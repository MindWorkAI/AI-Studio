namespace AIStudio.Provider.Anthropic;

/// <summary>
/// What one line of a streamed Anthropic messages call has to show to the user.
/// </summary>
/// <remarks>
/// Only text ever shows. Thinking does not: neither of the two paths has ever put it on screen,
/// and doing so would be a feature of its own rather than a side effect of streaming.
/// </remarks>
/// <param name="TextDelta">The text this line carried, empty when it carried none.</param>
/// <param name="Usage">What the provider said the request carried, unknown on every line but the message start.</param>
public readonly record struct AnthropicStreamPart(string TextDelta, TokenUsage Usage = default)
{
    /// <summary>
    /// The part of a line that says nothing to the user, such as an opening or closing block.
    /// </summary>
    public static AnthropicStreamPart Nothing => new(string.Empty);

    /// <summary>
    /// Whether this part has anything to show at all.
    /// </summary>
    /// <remarks>
    /// The usage is not part of that: it is nothing to show, and whether it reaches the answer at
    /// all is the tool calling loop's decision, which knows which round this is.
    /// </remarks>
    public bool HasContent => this.TextDelta.Length > 0;

    /// <summary>
    /// Whether this line carried thinking of the model, see ContentStreamChunk.IsReasoning.
    /// </summary>
    /// <remarks>
    /// The thinking itself still does not show; only that it happens does.
    /// </remarks>
    public bool IsReasoning { get; init; }

    /// <summary>
    /// Whether a block of thinking opened on this line.
    /// </summary>
    /// <remarks>
    /// The newer models keep their thinking to themselves unless they are asked for it: the block opens and closes, and no
    /// delta comes in between. Nothing of it shows, only its time counts, see ModelRequestTracker.
    /// </remarks>
    public bool StartsThinking { get; init; }

    /// <summary>
    /// Whether the model began to write a tool call on this line. Nothing of it shows, only its time counts, see ModelRequestTracker.
    /// </summary>
    public bool StartsToolCall { get; init; }
}