namespace AIStudio.Agents.Sessions;

/// <summary>
/// What a session of the agent team may use at most.
/// </summary>
/// <remarks>
/// A session keeps its own numbers, not merely its level: the numbers behind a level may change with a new version of AI
/// Studio, and the user may raise them while the team works. A number of 0 allows nothing.
/// </remarks>
public sealed class AgentSessionBudget
{
    /// <summary>
    /// The level the user chose. Only the numbers count.
    /// </summary>
    public AgentBudgetLevel Level { get; set; }

    /// <summary>
    /// How many tokens all runs together may use, counting the whole context of each request.
    /// </summary>
    public long MaximumTokens { get; set; }

    /// <summary>
    /// How many minutes the team may work, without the time it waits.
    /// </summary>
    public int MaximumActiveMinutes { get; set; }

    /// <summary>
    /// How many runs the team may start to delegate work to.
    /// </summary>
    public int MaximumSubAgents { get; set; }
}