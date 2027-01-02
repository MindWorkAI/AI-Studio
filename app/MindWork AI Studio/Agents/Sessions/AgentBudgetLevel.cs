namespace AIStudio.Agents.Sessions;

/// <summary>
/// How much the agent team may use for a task.
/// </summary>
public enum AgentBudgetLevel
{
    /// <summary>
    /// For a small task, which takes up to an hour.
    /// </summary>
    SMALL = 0,

    /// <summary>
    /// For a task which takes a few hours.
    /// </summary>
    MEDIUM,

    /// <summary>
    /// For a large task, e.g., one which runs overnight.
    /// </summary>
    LARGE,
}