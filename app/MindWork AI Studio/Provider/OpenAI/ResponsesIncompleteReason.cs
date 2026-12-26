namespace AIStudio.Provider.OpenAI;

/// <summary>
/// The reasons with which the Responses API ends a response as incomplete, and what they mean for its answer.
/// </summary>
/// <remarks>
/// OpenAI names these reasons, read on 2026-12-26 in the types of its Python SDK: "max_output_tokens", "max_messages",
/// "content_filter", "steered", and "reasoning_deadline_exceeded". A response which failed never gets here: BaseProvider
/// turns it into an error the user reads.
/// </remarks>
public static class ResponsesIncompleteReason
{
    private const string STATUS_INCOMPLETE = "incomplete";
    private const string MAX_OUTPUT_TOKENS = "max_output_tokens";
    private const string CONTENT_FILTER = "content_filter";

    /// <summary>
    /// Tells whether a response ended before the model was done with it, and why.
    /// </summary>
    /// <param name="response">The response the stream closed with, or null when it could not be read.</param>
    /// <param name="endedAsIncomplete">Whether the closing event itself says that the response is incomplete.</param>
    /// <returns>The early end, or null when the response is complete.</returns>
    public static EarlyAnswerEnd? ToEarlyAnswerEnd(ResponsesResponse? response, bool endedAsIncomplete)
    {
        // The event says it, and so does the response itself, which matters for a gateway that closes every stream alike:
        var reason = response?.IncompleteDetails?.Reason;
        if (!endedAsIncomplete && response?.Status is not STATUS_INCOMPLETE && string.IsNullOrWhiteSpace(reason))
            return null;

        return reason switch
        {
            MAX_OUTPUT_TOKENS => EarlyAnswerEnd.Of(EarlyAnswerEndReason.OUTPUT_LIMIT, reason),
            CONTENT_FILTER => EarlyAnswerEnd.Of(EarlyAnswerEndReason.CONTENT_FILTER, reason),

            _ => EarlyAnswerEnd.Of(EarlyAnswerEndReason.OTHER, string.IsNullOrWhiteSpace(reason) ? STATUS_INCOMPLETE : reason),
        };
    }
}