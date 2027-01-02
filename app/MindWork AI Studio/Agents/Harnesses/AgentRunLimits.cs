namespace AIStudio.Agents.Harnesses;

/// <summary>
/// What a single run of a role may use at most.
/// </summary>
/// <remarks>
/// They keep one run from using up the budget of its session. Once a run reaches one of them, it still hands in what it
/// has. The numbers stand in the code of the team and may change with a new version of AI Studio.
/// </remarks>
/// <param name="MaximumToolCalls">How many tools the run may call.</param>
/// <param name="MaximumToolResultCharacters">How many characters of tool results the run may read.</param>
/// <param name="MaximumTokens">How many tokens the run may use, counting the whole context of each request, or null when only the budget of the session counts.</param>
public sealed record AgentRunLimits(int MaximumToolCalls, int MaximumToolResultCharacters, long? MaximumTokens);