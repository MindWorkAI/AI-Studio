namespace AIStudio.Agents.Harnesses;

/// <summary>
/// How the work gets from one station of an agent team to another.
/// </summary>
public enum AgentFlowHandoverKind
{
    /// <summary>
    /// A kind this version of AI Studio does not know. No team may have one.
    /// </summary>
    UNKNOWN = 0,

    /// <summary>
    /// The first station is done, and the second one goes on.
    /// </summary>
    NEXT,

    /// <summary>
    /// The first station hands out work and gets a report back, as often as the budget allows.
    /// </summary>
    DELEGATION,
}