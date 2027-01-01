namespace AIStudio.Tools.ToolCallingSystem.Harness;

/// <summary>
/// What the caller of the tool calling loop learns before a request goes to the model, see ToolCallingPolicy.BeforeRequestAsync.
/// </summary>
/// <param name="Round">The number of the round, starting at 1. Every round hands the results of the one before to the model.</param>
/// <param name="Attempt">The number of the attempt at this round, starting at 1. The next one follows when the provider called an answer unusable.</param>
/// <param name="ToolCallCount">How many tools the run called so far.</param>
/// <param name="ToolResultCharacterCount">How many characters their results have together, as far as they count, see ToolCallOutcome.ResultBudgetCharacters.</param>
/// <param name="IsLastRound">Whether the run reached a limit, so the model may call no tool in this round.</param>
public sealed record ToolCallingRequestStart(int Round, int Attempt, int ToolCallCount, long ToolResultCharacterCount, bool IsLastRound);