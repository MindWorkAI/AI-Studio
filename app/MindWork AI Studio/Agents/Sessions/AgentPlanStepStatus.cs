namespace AIStudio.Agents.Sessions;

/// <summary>
/// How far a step of a plan has got.
/// </summary>
public enum AgentPlanStepStatus
{
    /// <summary>
    /// Nobody works on the step yet, or it has to be done again.
    /// </summary>
    OPEN = 0,

    /// <summary>
    /// A run works on the step.
    /// </summary>
    IN_PROGRESS,

    /// <summary>
    /// The step is done.
    /// </summary>
    DONE,

    /// <summary>
    /// The team left the step out, see AgentPlanStep.StatusReason.
    /// </summary>
    SKIPPED,
}