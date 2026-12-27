namespace AIStudio.Provider.Anthropic;

/// <summary>
/// What Anthropic says about a stop reason, which it does for a refusal.
/// </summary>
/// <param name="Category">The kind of policy which led to the refusal, such as "cyber". New kinds may come at any time, and there may be none.</param>
/// <param name="Explanation">A text for the user, whose wording may change at any time. There may be none.</param>
public sealed record AnthropicStopDetails(string? Category, string? Explanation);