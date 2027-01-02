namespace AIStudio.Agents.Sessions;

/// <summary>
/// How the agent team wants to do a task.
/// </summary>
public sealed class AgentPlan
{
    /// <summary>
    /// What the team wants to reach, as it understood the task.
    /// </summary>
    public string Goal { get; set; } = string.Empty;

    /// <summary>
    /// The steps, in the order of their numbers.
    /// </summary>
    public List<AgentPlanStep> Steps { get; set; } = [];

    /// <summary>
    /// When the user approved the plan, or null as long as nobody did.
    /// </summary>
    public DateTimeOffset? ApprovedAt { get; set; }
}