namespace AIStudio.Provider;

/// <summary>
/// What a provider said the model wrote for one request, in tokens.
/// </summary>
/// <remarks>
/// The counterpart to TokenUsage, which states what the request carried. Nobody needs this number to tell how large a
/// conversation is, since no later request carries the thinking. It tells what a request cost, and how fast the model wrote.
/// <br/><br/>
/// Null means that nobody stated the number. A 0 is a number: a model which did not think used 0 tokens for it.
/// </remarks>
/// <param name="TotalTokens">Everything the model wrote, the thinking and the tool calls included.</param>
/// <param name="ThinkingTokens">The share of it which the model only thought.</param>
public readonly record struct OutputTokenUsage(int? TotalTokens, int? ThinkingTokens)
{
    /// <summary>
    /// The output of a request nobody reported anything about.
    /// </summary>
    public static readonly OutputTokenUsage UNKNOWN = new();

    /// <summary>
    /// Whether the provider reported anything at all.
    /// </summary>
    public bool IsKnown => this.TotalTokens is not null || this.ThinkingTokens is not null;

    /// <summary>
    /// What the model wrote besides its thinking, or null when the two numbers do not say so.
    /// </summary>
    public int? AnswerTokens => this.TotalTokens - this.ThinkingTokens is >= 0 and var answerTokens ? answerTokens : null;

    /// <summary>
    /// Takes back every 0 which the answer itself proves wrong.
    /// </summary>
    /// <remarks>
    /// Some servers fill a field they know nothing about with a 0, such as Ollama the thinking in its Responses API.
    /// </remarks>
    /// <param name="hasOutput">Whether the model wrote anything, be it text, a tool call, or thinking.</param>
    /// <param name="hasThinking">Whether the model was seen thinking.</param>
    /// <returns>The usage without the zeros which cannot be true.</returns>
    public OutputTokenUsage WithoutDisprovedZeros(bool hasOutput, bool hasThinking) => new(
        hasOutput && this.TotalTokens is 0 ? null : this.TotalTokens,
        hasThinking && this.ThinkingTokens is 0 ? null : this.ThinkingTokens);
}