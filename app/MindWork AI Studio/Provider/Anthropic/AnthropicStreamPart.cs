namespace AIStudio.Provider.Anthropic;

/// <summary>
/// What one line of a streamed Anthropic messages call has to show to the user.
/// </summary>
/// <remarks>
/// Thinking travels apart from the text, so that it never becomes part of the answer; it only tells
/// that the model thinks, see ContentStreamChunk.IsReasoning.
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
    /// Whether this line carried thinking of the model, or opened or closed a block of thoughts, see
    /// ContentStreamChunk.IsReasoning.
    /// </summary>
    /// <remarks>
    /// The thinking itself still does not show; only that it happens does. The start and the end of a
    /// block count as well, so that how long the model thought shows also when its thoughts arrive
    /// without text, as redacted ones always do.
    /// </remarks>
    public bool IsReasoning { get; init; }
}