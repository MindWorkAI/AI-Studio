using AIStudio.Provider;

namespace AIStudio.AIOperations;

/// <summary>
/// What a model answered to the request of an AI operation.
/// </summary>
/// <param name="Text">The text of the answer; empty when there is none.</param>
/// <param name="EarlyEnd">Why the provider ended the answer before the model was done with it, or null when it did not. The text, if any, is incomplete then.</param>
public sealed record AIOperationAnswer(string Text, EarlyAnswerEnd? EarlyEnd)
{
    /// <summary>
    /// No answer at all, e.g., because the provider must not see the request.
    /// </summary>
    public static readonly AIOperationAnswer NONE = new(string.Empty, null);

    /// <summary>
    /// Whether the answer holds no text.
    /// </summary>
    public bool IsEmpty => string.IsNullOrWhiteSpace(this.Text);
}