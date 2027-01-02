using AIStudio.Settings.DataModel;

namespace AIStudio.Agents.Sessions;

/// <summary>
/// Knows what a team may use at each level, and what a new session gets.
/// </summary>
/// <remarks>
/// The numbers are estimates and may change with every version: a session keeps the numbers it started with. Since the whole
/// context of every request counts, a run which reads a lot uses several hundred thousand tokens.
/// </remarks>
public static class AgentBudget
{
    /// <summary>
    /// What a level allows, before the limits of the settings.
    /// </summary>
    /// <param name="level">The level.</param>
    public static AgentSessionBudget Of(AgentBudgetLevel level) => level switch
    {
        AgentBudgetLevel.LARGE => new() { Level = level, MaximumTokens = 20_000_000, MaximumActiveMinutes = 600, MaximumSubAgents = 80 },
        AgentBudgetLevel.MEDIUM => new() { Level = level, MaximumTokens = 6_000_000, MaximumActiveMinutes = 180, MaximumSubAgents = 24 },
        _ => new() { Level = AgentBudgetLevel.SMALL, MaximumTokens = 2_000_000, MaximumActiveMinutes = 60, MaximumSubAgents = 8 },
    };

    /// <summary>
    /// Keeps a budget within the limits of the settings, e.g., the one of a level or numbers the user entered.
    /// </summary>
    /// <param name="budget">The budget.</param>
    /// <param name="settings">The settings, whose limits always win.</param>
    /// <returns>A new budget, whose numbers are never larger than those of the settings.</returns>
    public static AgentSessionBudget Limit(AgentSessionBudget budget, DataAgentMode settings) => new()
    {
        Level = budget.Level,
        MaximumTokens = Math.Min(budget.MaximumTokens, settings.EffectiveMaximumTokens),
        MaximumActiveMinutes = Math.Min(budget.MaximumActiveMinutes, settings.EffectiveMaximumActiveMinutes),
        MaximumSubAgents = Math.Min(budget.MaximumSubAgents, settings.EffectiveMaximumSubAgents),
    };
}