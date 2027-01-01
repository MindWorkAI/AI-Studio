namespace AIStudio.Provider.OpenAI;

/// <summary>
/// What one line of a streamed Responses API call has to show to the user.
/// </summary>
/// <param name="TextDelta">The text this line carried, empty when it carried none.</param>
/// <param name="Sources">The sources this line announced, empty when it announced none.</param>
/// <param name="Usage">What the provider said the request cost, unknown on every line but the completed event.</param>
public readonly record struct ResponsesStreamPart(string TextDelta, IList<ISource> Sources, TokenUsage Usage = default)
{
    /// <summary>
    /// The part of a line which says nothing to the user, such as a bookkeeping event.
    /// </summary>
    public static ResponsesStreamPart Nothing => new(string.Empty, []);

    /// <summary>
    /// The part of a line which says that the model reasons, and nothing else.
    /// </summary>
    public static ResponsesStreamPart Reasoning => new(string.Empty, []) { IsReasoning = true };

    /// <summary>
    /// The part of a line with which the model begins to write a tool call.
    /// </summary>
    public static ResponsesStreamPart ToolCall => new(string.Empty, []) { StartsToolCall = true };

    /// <summary>
    /// Whether this part has anything to show at all.
    /// </summary>
    /// <remarks>
    /// The usage is not part of that: it is nothing to show, and whether it reaches the answer at
    /// all is the tool calling loop's decision, which knows which round this is.
    /// </remarks>
    public bool HasContent => this.TextDelta.Length > 0 || this.Sources.Count > 0;

    /// <summary>
    /// Whether this line says that the model reasons, see ContentStreamChunk.IsReasoning.
    /// </summary>
    public bool IsReasoning { get; init; }

    /// <summary>
    /// Whether the model began to write a tool call on this line. Nothing of it shows, only its time counts, see ModelRequestTracker.
    /// </summary>
    public bool StartsToolCall { get; init; }
}