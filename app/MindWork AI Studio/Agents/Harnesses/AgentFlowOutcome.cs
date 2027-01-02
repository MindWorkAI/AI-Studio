namespace AIStudio.Agents.Harnesses;

/// <summary>
/// How a station of an agent team ended, which decides where the work goes from there.
/// </summary>
public enum AgentFlowOutcome
{
    /// <summary>
    /// The station did its work, and nothing is decided there.
    /// </summary>
    DONE = 0,

    /// <summary>
    /// What the station looked at is good as it is.
    /// </summary>
    APPROVED,

    /// <summary>
    /// What the station looked at has to change.
    /// </summary>
    NEEDS_CHANGES,
}