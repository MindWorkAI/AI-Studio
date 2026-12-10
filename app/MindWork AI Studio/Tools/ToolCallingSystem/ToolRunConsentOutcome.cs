namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// What the user decided before a run whose tool calls nobody sees, see ToolRunConsentService.
/// </summary>
public enum ToolRunConsentOutcome
{
    /// <summary>
    /// Nothing to decide: none of the tools needs confirmation, or the user decided about them before.
    /// </summary>
    NOT_NEEDED,

    /// <summary>
    /// The tools which need confirmation may run without asking during the run.
    /// </summary>
    ALLOWED,

    /// <summary>
    /// The run starts, but calls which need confirmation do not run.
    /// </summary>
    WITHOUT_TOOLS,

    /// <summary>
    /// The run does not start.
    /// </summary>
    CANCELED,
}