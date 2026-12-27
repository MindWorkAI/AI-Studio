using AIStudio.Models;

namespace AIStudio.Tools.ToolCallingSystem.ToolSearch;

/// <summary>
/// Decides when the model searches its tools instead of getting all of them right away.
/// </summary>
/// <remarks>
/// The definitions and instructions of the tools travel with every request. A few tools are worth it, since a search
/// costs a round of the answer. Many of them leave a small model little room for the conversation, and make every
/// request to a large one more expensive.
/// </remarks>
public static class ToolSearchRules
{
    /// <summary>
    /// How often a model may search within one answer.
    /// </summary>
    /// <remarks>
    /// Searches do not count to ToolSelectionRules.MAX_TOOL_CALLS, since they only make up for tools the model did not
    /// get right away. A search beyond this limit does count, so a model which searches forever still comes to an end.
    /// </remarks>
    public const int MAX_SEARCHES = 5;

    /// <summary>
    /// The share of the context window the tools may take before the model has to search them.
    /// </summary>
    public const double MAX_SHARE_OF_CONTEXT_WINDOW = 0.1;

    /// <summary>
    /// The tokens the tools may take at most before the model has to search them, however large its context window is.
    /// </summary>
    public const int MAX_TOKENS = 10_000;

    /// <summary>
    /// The tokens the tools may take when nobody knows the context window.
    /// </summary>
    public const int MAX_TOKENS_IN_UNKNOWN_WINDOW = 3_000;

    /// <summary>
    /// How many characters count as one token.
    /// </summary>
    /// <remarks>
    /// An estimate is enough to choose between two ways which both work. It needs no tokenizer, so it is the same for
    /// every model, costs nothing, and does not change once a tokenizer was loaded.
    /// </remarks>
    private const int CHARACTERS_PER_TOKEN = 4;

    /// <summary>
    /// Estimates the tokens of a text of this length.
    /// </summary>
    /// <param name="characters">The length of the text.</param>
    public static int EstimateTokens(int characters) => characters / CHARACTERS_PER_TOKEN;

    /// <summary>
    /// How many tokens the tools of a request may take before the model has to search them.
    /// </summary>
    /// <param name="contextWindow">The context window of the model.</param>
    /// <returns>The threshold.</returns>
    public static int GetThreshold(ContextWindow contextWindow) => contextWindow is { IsKnown: true, DefaultTokens: > 0 }
        ? (int)Math.Min(contextWindow.DefaultTokens * MAX_SHARE_OF_CONTEXT_WINDOW, MAX_TOKENS)
        : MAX_TOKENS_IN_UNKNOWN_WINDOW;
}