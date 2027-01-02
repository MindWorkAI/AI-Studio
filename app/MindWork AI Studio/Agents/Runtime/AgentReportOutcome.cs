namespace AIStudio.Agents.Runtime;

/// <summary>
/// How a run of an agent team ended, as its model says.
/// </summary>
public enum AgentReportOutcome
{
    /// <summary>
    /// The run did everything it was to do.
    /// </summary>
    DONE,

    /// <summary>
    /// The run has something to show, but not everything.
    /// </summary>
    PARTIAL,

    /// <summary>
    /// The run has nothing to show.
    /// </summary>
    FAILED,

    /// <summary>
    /// What the run reviewed is good as it is. Only for a role which decides, see AgentFlow.IsDecidedBy.
    /// </summary>
    APPROVED,

    /// <summary>
    /// What the run reviewed has to change. Only for a role which decides, see AgentFlow.IsDecidedBy.
    /// </summary>
    NEEDS_CHANGES,
}