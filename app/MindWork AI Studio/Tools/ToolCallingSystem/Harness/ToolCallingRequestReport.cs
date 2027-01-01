using AIStudio.Provider;

namespace AIStudio.Tools.ToolCallingSystem.Harness;

/// <summary>
/// What happened to one request of the tool calling loop, see IToolCallingObserver.
/// </summary>
/// <remarks>
/// Null and UNKNOWN mean that nobody stated a value. A 0 is a value.
/// </remarks>
/// <param name="Round">The number of the round, starting at 1, see ToolCallingRequestStart.</param>
/// <param name="Attempt">The number of the attempt at this round, starting at 1.</param>
/// <param name="IsLastRound">Whether the model was told that it may call no tool anymore.</param>
public sealed record ToolCallingRequestReport(int Round, int Attempt, bool IsLastRound)
{
    /// <summary>
    /// What became of the request.
    /// </summary>
    public ToolCallingRequestOutcome Outcome { get; init; }

    /// <summary>
    /// Why the provider ended the answer early, set for ENDED_EARLY only.
    /// </summary>
    public EarlyAnswerEnd? EarlyEnd { get; init; }

    /// <summary>
    /// Why the request failed, set for FAILED only.
    /// </summary>
    public ModelRequestFailure? Failure { get; init; }

    /// <summary>
    /// The attempts which failed before the last one, in the order they went out. Not the attempts at the round, which are
    /// requests of their own.
    /// </summary>
    public IReadOnlyList<ModelRequestFailedAttempt> FailedAttempts { get; init; } = [];

    /// <summary>
    /// How many tokens the request carried, as the provider counted them.
    /// </summary>
    public int? PromptTokens { get; init; }

    /// <summary>
    /// What the provider said the model wrote, without the zeros which the answer itself proves wrong.
    /// </summary>
    public OutputTokenUsage OutputUsage { get; init; }

    /// <summary>
    /// How long the request took, as AI Studio measured it.
    /// </summary>
    public required ModelRequestTimes Times { get; init; }

    /// <summary>
    /// What the server said about its own times.
    /// </summary>
    public ServerTimings ServerTimings { get; init; }
}