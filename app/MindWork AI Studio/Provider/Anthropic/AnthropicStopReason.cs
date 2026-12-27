namespace AIStudio.Provider.Anthropic;

/// <summary>
/// The reasons with which Anthropic ends a message, and what they mean for its answer.
/// </summary>
/// <remarks>
/// See https://platform.claude.com/docs/en/build-with-claude/handling-stop-reasons, read on 2026-12-26. The tools of a
/// message may run only when it ended with the reason "tool_use".
/// </remarks>
public static class AnthropicStopReason
{
    private const string END_TURN = "end_turn";
    private const string STOP_SEQUENCE = "stop_sequence";
    private const string TOOL_USE = "tool_use";
    private const string MAX_TOKENS = "max_tokens";
    private const string MODEL_CONTEXT_WINDOW_EXCEEDED = "model_context_window_exceeded";
    private const string REFUSAL = "refusal";

    /// <summary>
    /// The reason of an answer which does not match the schema of a strict tool or of the output format.
    /// </summary>
    public const string SCHEMA_ENFORCEMENT_FAILED = "schema_enforcement_failed";

    /// <summary>
    /// Tells whether a message ended before the model was done with it, and why.
    /// </summary>
    /// <remarks>
    /// A reason we do not know counts as an early end, since Anthropic adds new ones for just that, such as
    /// "server_timeout". A gateway which names no reason at all says nothing about the answer, so it counts as complete.
    /// </remarks>
    /// <param name="stopReason">The stop reason, empty when the message came without one.</param>
    /// <param name="details">What Anthropic says about it.</param>
    /// <param name="hasToolUses">Whether the message holds tool calls, which only the reason "tool_use" allows to run.</param>
    /// <returns>The early end, or null when the model finished its message.</returns>
    public static EarlyAnswerEnd? ToEarlyAnswerEnd(string? stopReason, AnthropicStopDetails? details, bool hasToolUses) => stopReason switch
    {
        null or "" or TOOL_USE => null,
        END_TURN or STOP_SEQUENCE when !hasToolUses => null,

        MAX_TOKENS => EarlyAnswerEnd.Of(EarlyAnswerEndReason.OUTPUT_LIMIT, stopReason),
        MODEL_CONTEXT_WINDOW_EXCEEDED => EarlyAnswerEnd.Of(EarlyAnswerEndReason.CONTEXT_WINDOW, stopReason),
        REFUSAL => EarlyAnswerEnd.Of(EarlyAnswerEndReason.REFUSAL, string.IsNullOrWhiteSpace(details?.Category) ? stopReason : $"{stopReason}/{details.Category}", details?.Explanation),

        _ => EarlyAnswerEnd.Of(EarlyAnswerEndReason.OTHER, stopReason),
    };
}