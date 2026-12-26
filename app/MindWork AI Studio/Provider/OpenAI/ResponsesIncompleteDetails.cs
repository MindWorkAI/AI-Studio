namespace AIStudio.Provider.OpenAI;

/// <summary>
/// What the Responses API says about a response which ended as incomplete.
/// </summary>
/// <param name="Reason">Why the response is incomplete, see ResponsesIncompleteReason.</param>
public sealed record ResponsesIncompleteDetails(string? Reason);