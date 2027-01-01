using System.Collections.Frozen;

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
    /// The IDs of the tools which end the run once a call of theirs succeeded, such as one which hands over a report.
    /// </summary>
    /// <remarks>
    /// Such a tool runs after all other calls of its round, even beyond the limits, since nothing follows it. It does not run
    /// when another call of its round failed, because it may claim what did just not work: the model learns of both and gets
    /// another round. Only once a limit is reached, it runs all the same, since no later round could call it. When the tool
    /// itself fails, the run goes on within its limits. A run which ends this way needs no text, so no notice stands in
    /// place of an answer.
    /// </remarks>
    public IReadOnlySet<string> EndingToolIds { get; init; } = FrozenSet<string>.Empty;

    /// <summary>
    /// Keeps large tool results out of the context of the model, or null to hand over every result as a whole.
    /// </summary>
    /// <remarks>
    /// Only the result of a successful call is offered to it: the model needs all of a failure to do better, and a tool which
    /// ends the run brings nothing to read. Only what the model gets counts to the limit of characters.
    /// </remarks>
    public IToolResultOffloader? ResultOffloader { get; init; }

    /// <summary>
    /// Hears about every request, every tool call, and the end of the run, or null when nobody wants to know.
    /// </summary>
    public IToolCallingObserver? Observer { get; init; }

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