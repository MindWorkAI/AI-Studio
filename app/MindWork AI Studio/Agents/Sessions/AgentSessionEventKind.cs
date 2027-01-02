namespace AIStudio.Agents.Sessions;

/// <summary>
/// What happened in a session of the agent team.
/// </summary>
public enum AgentSessionEventKind
{
    /// <summary>
    /// Something which only a newer version of AI Studio knows.
    /// </summary>
    UNKNOWN = 0,

    /// <summary>
    /// The session got another status.
    /// </summary>
    STATUS_CHANGED,

    /// <summary>
    /// The team handed in a plan.
    /// </summary>
    PLAN_SUBMITTED,

    /// <summary>
    /// The user approved the plan, or asked for another one.
    /// </summary>
    PLAN_DECIDED,

    /// <summary>
    /// A step of the plan got another status.
    /// </summary>
    STEP_CHANGED,

    /// <summary>
    /// A run began.
    /// </summary>
    RUN_STARTED,

    /// <summary>
    /// A run ended.
    /// </summary>
    RUN_ENDED,

    /// <summary>
    /// A model answered a request.
    /// </summary>
    MODEL_REQUEST,

    /// <summary>
    /// A tool ran.
    /// </summary>
    TOOL_CALL,

    /// <summary>
    /// The team waited, e.g., for the user, a provider, or the pause between two steps.
    /// </summary>
    WAITED,

    /// <summary>
    /// A run stored a material.
    /// </summary>
    MATERIAL_STORED,

    /// <summary>
    /// A run wrote a file.
    /// </summary>
    FILE_WRITTEN,

    /// <summary>
    /// The team asked the user something.
    /// </summary>
    QUESTION_ASKED,

    /// <summary>
    /// The user answered a question of the team.
    /// </summary>
    QUESTION_ANSWERED,
}