namespace AIStudio.Agents.Harnesses;

/// <summary>
/// What happens at a station of the flow of an agent team.
/// </summary>
public enum AgentFlowStationKind
{
    /// <summary>
    /// A kind this version of AI Studio does not know. No team may have one.
    /// </summary>
    UNKNOWN = 0,

    /// <summary>
    /// Where the work begins: the user states the task.
    /// </summary>
    TASK,

    /// <summary>
    /// One role works, or several side by side.
    /// </summary>
    ROLES,

    /// <summary>
    /// The team waits until the user decided.
    /// </summary>
    USER_DECISION,

    /// <summary>
    /// Where the work ends: the user gets the result.
    /// </summary>
    RESULT,
}