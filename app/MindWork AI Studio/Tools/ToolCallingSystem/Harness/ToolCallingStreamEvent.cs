using AIStudio.Provider;

namespace AIStudio.Tools.ToolCallingSystem.Harness;

/// <summary>
/// One event of a streamed round of a tool calling conversation.
/// </summary>
/// <remarks>
/// Text arrives while the round is still running, its outcome only at the end. A round which ends
/// with neither a ROUND_COMPLETED nor a ROUND_DISCARDED event has failed: that is how a failed
/// request, or a stream which a stop, a timeout, or a broken connection cut off, is told apart from
/// a round which simply had nothing to say. The user has already been told what went wrong in that
/// case, and a stop is no error, so the loop ends without a message of its own.
/// </remarks>
/// <param name="Kind">What this event carries.</param>
/// <param name="Delta">The piece of text, set for TEXT_DELTA events only.</param>
/// <param name="Round">The round's outcome, set for ROUND_COMPLETED events only.</param>
public sealed record ToolCallingStreamEvent(ToolCallingStreamEventKind Kind, ContentStreamChunk? Delta, ToolCallingRound? Round)
{
    /// <summary>
    /// Why the answer must not be used, in the words of the provider, set for ROUND_DISCARDED events only.
    /// </summary>
    /// <remarks>
    /// Meant for the log, so an adapter puts the name of the reason here, never anything the model wrote.
    /// </remarks>
    public string DiscardReason { get; init; } = string.Empty;

    /// <summary>
    /// Creates an event for a piece of text, along with the sources it brought.
    /// </summary>
    /// <param name="delta">The chunk to show.</param>
    public static ToolCallingStreamEvent TextDelta(ContentStreamChunk delta) => new(ToolCallingStreamEventKind.TEXT_DELTA, delta, null);
    
    /// <summary>
    /// Creates an event for a piece of text without any sources.
    /// </summary>
    /// <param name="text">The text to show.</param>
    public static ToolCallingStreamEvent TextDelta(string text) => new(ToolCallingStreamEventKind.TEXT_DELTA, new ContentStreamChunk(text, []), null);
    
    /// <summary>
    /// Creates the event which ends a round.
    /// </summary>
    /// <param name="round">The round's outcome.</param>
    public static ToolCallingStreamEvent RoundCompleted(ToolCallingRound round) => new(ToolCallingStreamEventKind.ROUND_COMPLETED, null, round);

    /// <summary>
    /// Creates the event which ends a round whose answer must not be used.
    /// </summary>
    /// <param name="reason">The reason the provider gave, for the log.</param>
    public static ToolCallingStreamEvent RoundDiscarded(string reason) => new(ToolCallingStreamEventKind.ROUND_DISCARDED, null, null) { DiscardReason = reason };
}