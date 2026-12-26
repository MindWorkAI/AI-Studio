namespace AIStudio.Provider.OpenAI;

/// <summary>
/// The reasons with which a provider ends an answer of the Chat Completions API, and what they mean for it.
/// </summary>
/// <remarks>
/// Only the reasons listed here count as an early end; every other one means that the answer is complete. Many servers
/// speak this API, and some name a reason of their own or none at all, or they end an answer with "stop" although it
/// asks for tools, as Google does. All values were looked up on 2026-12-26, in the documentation of their providers
/// where no other source is named.
/// </remarks>
public static class ChatCompletionFinishReason
{
    // OpenAI, and everybody else. A server without a separate limit for the answer, such as vLLM, says "length" as well
    // once the context window is full, and LiteLLM translates the full context window of other APIs into it:
    private const string LENGTH = "length";
    private const string CONTENT_FILTER = "content_filter";

    // Mistral, and Z.ai with its GLM models:
    private const string MODEL_LENGTH = "model_length";
    private const string MODEL_CONTEXT_WINDOW_EXCEEDED = "model_context_window_exceeded";
    private const string SENSITIVE = "sensitive";

    // The server failed in the middle of the answer: Mistral, OpenRouter, and vLLM; DeepSeek; Z.ai:
    private const string ERROR = "error";
    private const string INSUFFICIENT_SYSTEM_RESOURCE = "insufficient_system_resource";
    private const string NETWORK_ERROR = "network_error";

    // Somebody or something stopped the answer: DeepSeek; vLLM, the last one for a model which repeats itself:
    private const string ABORTED = "aborted";
    private const string ABORT = "abort";
    private const string REPETITION = "repetition";

    // Google could not read the tool call of its model. Its documentation is silent about this one; users report it:
    private const string MALFORMED_FUNCTION_CALL = "malformed_function_call";

    /// <summary>
    /// Tells whether an answer ended before the model was done with it, and why.
    /// </summary>
    /// <param name="finishReason">The finish reason, empty as long as the provider named none.</param>
    /// <returns>The early end, or null when the answer goes on, or when the model finished it.</returns>
    public static EarlyAnswerEnd? ToEarlyAnswerEnd(string? finishReason)
    {
        if (string.IsNullOrWhiteSpace(finishReason))
            return null;

        return finishReason.ToLowerInvariant() switch
        {
            LENGTH => EarlyAnswerEnd.Of(EarlyAnswerEndReason.OUTPUT_LIMIT, finishReason),
            MODEL_LENGTH or MODEL_CONTEXT_WINDOW_EXCEEDED => EarlyAnswerEnd.Of(EarlyAnswerEndReason.CONTEXT_WINDOW, finishReason),
            CONTENT_FILTER or SENSITIVE => EarlyAnswerEnd.Of(EarlyAnswerEndReason.CONTENT_FILTER, finishReason),
            ERROR or INSUFFICIENT_SYSTEM_RESOURCE or NETWORK_ERROR or ABORTED or ABORT or REPETITION or MALFORMED_FUNCTION_CALL => EarlyAnswerEnd.Of(EarlyAnswerEndReason.OTHER, finishReason),

            _ => null,
        };
    }
}