namespace AIStudio.Provider;

/// <summary>
/// Why a provider ended an answer before the model was done with it, see EarlyAnswerEnd.
/// </summary>
/// <remarks>
/// Stored with the answers of a chat, so a name stays what it is.
/// </remarks>
public enum EarlyAnswerEndReason
{
    /// <summary>
    /// The provider gave another reason, or none we know.
    /// </summary>
    OTHER,

    /// <summary>
    /// The answer reached the largest number of tokens the request, or the model, allows. Thinking counts as well.
    /// </summary>
    OUTPUT_LIMIT,

    /// <summary>
    /// The conversation and the answer fill the context window of the model.
    /// </summary>
    CONTEXT_WINDOW,

    /// <summary>
    /// The model or its provider declined to answer, before the first word or in the middle of the text.
    /// </summary>
    REFUSAL,

    /// <summary>
    /// A content filter of the provider stopped the answer.
    /// </summary>
    CONTENT_FILTER,
}