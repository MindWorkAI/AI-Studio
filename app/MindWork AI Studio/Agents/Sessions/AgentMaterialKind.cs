namespace AIStudio.Agents.Sessions;

/// <summary>
/// What a material of an agent session is.
/// </summary>
public enum AgentMaterialKind
{
    /// <summary>
    /// What a tool returned, too long for the context of the model which called it.
    /// </summary>
    TOOL_RESULT = 0,

    /// <summary>
    /// What a run reported to the one which gave it the work.
    /// </summary>
    REPORT,

    /// <summary>
    /// What a run wrote down for itself, to go on with a fresh context.
    /// </summary>
    NOTE,

    /// <summary>
    /// What the team hands over to the user.
    /// </summary>
    FINAL,
}