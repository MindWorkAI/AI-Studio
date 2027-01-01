using AIStudio.Tools.ToolCallingSystem.ToolSearch;

namespace AIStudio.Tools.ToolCallingSystem.Harness;

/// <summary>
/// The rules under which a caller runs the tool calling loop, such as how many tools it may call.
/// </summary>
/// <remarks>
/// The chat and the assistants keep to CHAT. Whoever works for longer than one answer, such as an agent, puts rules of
/// its own into ChatThread.RuntimeToolCallingPolicy before it sends the chat.
/// </remarks>
public sealed record ToolCallingPolicy
{
    /// <summary>
    /// The rules of an answer in the chat or in an assistant.
    /// </summary>
    public static readonly ToolCallingPolicy CHAT = new();

    /// <summary>
    /// How many tools one run may call.
    /// </summary>
    public int MaxToolCalls { get; init; } = ToolSelectionRules.MAX_TOOL_CALLS;

    /// <summary>
    /// How many characters the results of all tool calls of one run may have together.
    /// </summary>
    public long MaxToolResultCharacters { get; init; } = ToolSelectionRules.MAX_TOOL_RESULT_CHARACTERS;

    /// <summary>
    /// How often the model may search its tools in one run, see ToolSearchRules.MAX_SEARCHES.
    /// </summary>
    public int MaxToolSearches { get; init; } = ToolSearchRules.MAX_SEARCHES;

    /// <summary>
    /// What the model is told for its last round once a limit is reached, or null for the request for a final answer.
    /// </summary>
    /// <remarks>
    /// For a caller who wants something else than an answer to the user then, such as a note on how far the work got.
    /// </remarks>
    public string? LimitInstruction { get; init; }

    /// <summary>
    /// Asks the caller before each request to the model, or null when nobody has to be asked.
    /// </summary>
    /// <remarks>
    /// Each attempt at a round is a request of its own. The caller may take its time, e.g., while the user paused the run:
    /// nothing is measured yet, and a stop ends the wait through the token. An exception leaves the loop as it is, except
    /// for the one of a stop, which ends the run as quietly as every stop.
    /// </remarks>
    public Func<ToolCallingRequestStart, CancellationToken, Task<ToolCallingRequestDecision>>? BeforeRequestAsync { get; init; }
}