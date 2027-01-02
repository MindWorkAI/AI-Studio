namespace AIStudio.Agents.Sessions;

/// <summary>
/// How far the work on a task of the agent team has got.
/// </summary>
public enum AgentSessionStatus
{
    /// <summary>
    /// The session exists, and nobody works on it yet.
    /// </summary>
    CREATED = 0,

    /// <summary>
    /// The team plans how to do the task.
    /// </summary>
    PLANNING,

    /// <summary>
    /// The plan is there, and the user has to approve it.
    /// </summary>
    WAITING_FOR_APPROVAL,

    /// <summary>
    /// The team asked the user something.
    /// </summary>
    WAITING_FOR_USER,

    /// <summary>
    /// The budget is used up, and the user decides whether the team gets more.
    /// </summary>
    WAITING_FOR_BUDGET,

    /// <summary>
    /// The team works along the plan.
    /// </summary>
    RUNNING,

    /// <summary>
    /// The user paused the work.
    /// </summary>
    PAUSED,

    /// <summary>
    /// Something kept the team from going on, e.g., the end of AI Studio or an error of the provider. Nothing goes on by itself.
    /// </summary>
    INTERRUPTED,

    /// <summary>
    /// The task is done.
    /// </summary>
    COMPLETED,

    /// <summary>
    /// The user took what was there as the result, so parts of the plan may be missing.
    /// </summary>
    PARTIALLY_COMPLETED,

    /// <summary>
    /// The user stopped the work for good.
    /// </summary>
    STOPPED,
}